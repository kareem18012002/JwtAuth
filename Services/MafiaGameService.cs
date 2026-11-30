using System.Collections.Concurrent;
using System.Security.Cryptography;
using Mafia.Api.Contracts;
using Mafia.Api.Domain;
using Mafia.Api.Hubs;
using Mafia.Api.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Mafia.Api.Services;

public sealed class MafiaGameService(AppDbContext db, IHubContext<RoomHub> hub)
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> RoomGates = new();

    public async Task<RoomDetailsResponse> CreateAsync(Guid playerId, CreateRoomRequest? request, CancellationToken ct)
    {
        var player = await db.Players.FindAsync([playerId], ct) ?? throw new DomainException(401, "Account no longer exists.");
        var config = request ?? new CreateRoomRequest();
        ValidateSettings(config);
        var code = await NewCodeAsync(ct);
        var room = new GameRoom
        {
            Id = Guid.NewGuid(),
            Code = code,
            HostPlayerId = playerId,
            MaxPlayers = config.MaxPlayers,
            MafiaCount = config.MafiaCount,
            DoctorCount = config.DoctorCount,
            DetectiveCount = config.DetectiveCount,
            NightSeconds = config.NightSeconds,
            DaySeconds = config.DaySeconds,
            VotingSeconds = config.VotingSeconds
        };
        db.Rooms.Add(room);
        db.RoomMembers.Add(new RoomMember { RoomId = room.Id, PlayerId = playerId, IsHost = true });
        await db.SaveChangesAsync(ct);
        return await DetailsAsync(room, ct);
    }

    public async Task<RoomDetailsResponse> JoinAsync(string code, Guid playerId, string? displayName, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct);
        var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct);
            var member = await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.PlayerId == playerId, ct);
            if (member is null)
            {
                if (room.Phase != RoomPhase.Lobby) throw new DomainException(409, "The game has already started.");
                if (await db.RoomMembers.CountAsync(x => x.RoomId == room.Id, ct) >= room.MaxPlayers)
                    throw new DomainException(409, "This room is full.");
                var player = await db.Players.FindAsync([playerId], ct) ?? throw new DomainException(401, "Account no longer exists.");
                if (!string.IsNullOrWhiteSpace(displayName)) player.DisplayName = NormalizeName(displayName);
                member = new RoomMember { RoomId = room.Id, PlayerId = playerId, IsHost = room.HostPlayerId == playerId };
                db.RoomMembers.Add(member);
            }
            member.IsConnected = true; member.LastSeenAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return await PublishAndReturnAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<RoomDetailsResponse> GetRoomAsync(string code, CancellationToken ct) => await DetailsAsync(await FindRoomAsync(code, ct), ct);

    public async Task LeaveAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct);
            var member = await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.PlayerId == playerId, ct)
                ?? throw new DomainException(404, "You are not a member of this room.");
            db.RoomMembers.Remove(member);
            await db.SaveChangesAsync(ct);
            await TransferHostOrDeleteAsync(room, ct);
            if (await db.Rooms.AnyAsync(x => x.Id == room.Id, ct)) await PublishAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task PresenceAsync(string code, Guid playerId, bool connected, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            var member = await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.PlayerId == playerId, ct)
                ?? throw new DomainException(404, "You are not a member of this room.");
            member.IsConnected = connected; member.LastSeenAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            if (!connected) await TransferHostOrDeleteAsync(room, ct);
            if (await db.Rooms.AnyAsync(x => x.Id == room.Id, ct)) await PublishAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<RoomDetailsResponse> UpdateSettingsAsync(string code, Guid playerId, CreateRoomRequest request, CancellationToken ct)
    {
        ValidateSettings(request);
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct); RequireHost(room, playerId);
            if (room.Phase != RoomPhase.Lobby) throw new DomainException(409, "Room settings are locked after the game starts.");
            room.MaxPlayers = request.MaxPlayers; room.MafiaCount = request.MafiaCount;
            room.DoctorCount = request.DoctorCount; room.DetectiveCount = request.DetectiveCount;
            room.NightSeconds = request.NightSeconds; room.DaySeconds = request.DaySeconds;
            room.VotingSeconds = request.VotingSeconds;
            if (await db.RoomMembers.CountAsync(x => x.RoomId == room.Id) > room.MaxPlayers)
                throw new DomainException(409, "The new capacity is below the current player count.");
            await db.SaveChangesAsync(ct); return await PublishAndReturnAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<RoomDetailsResponse> RematchAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct); RequireHost(room, playerId);
            if (room.Phase != RoomPhase.Finished) throw new DomainException(409, "A rematch is available after the game ends.");
            var members = await db.RoomMembers.Where(x => x.RoomId == room.Id).ToListAsync(ct);
            foreach (var member in members) { member.Role = null; member.IsAlive = true; }
            db.Actions.RemoveRange(db.Actions.Where(x => x.RoomId == room.Id));
            db.Ballots.RemoveRange(db.Ballots.Where(x => x.RoomId == room.Id));
            db.Messages.RemoveRange(db.Messages.Where(x => x.RoomId == room.Id));
            room.Round = 0; room.Phase = RoomPhase.Lobby; room.WinningSide = null; room.DeadlineAt = null;
            await db.SaveChangesAsync(ct); return await PublishAndReturnAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task StartAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct); RequireHost(room, playerId);
            var members = await db.RoomMembers.Where(x => x.RoomId == room.Id && x.IsConnected).OrderBy(x => x.JoinedAt).ToListAsync(ct);
            if (members.Count < 5) throw new DomainException(409, "At least five connected players are required.");
            if (members.Count > room.MaxPlayers || room.MafiaCount + room.DoctorCount + room.DetectiveCount >= members.Count)
                throw new DomainException(409, "Role settings do not fit the connected players.");
            var roles = Enumerable.Repeat(PlayerRole.Mafia, room.MafiaCount)
                .Concat(Enumerable.Repeat(PlayerRole.Doctor, room.DoctorCount))
                .Concat(Enumerable.Repeat(PlayerRole.Detective, room.DetectiveCount))
                .Concat(Enumerable.Repeat(PlayerRole.Citizen, members.Count - room.MafiaCount - room.DoctorCount - room.DetectiveCount)).ToList();
            RandomNumberGenerator.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(roles));
            for (var i = 0; i < members.Count; i++) { members[i].Role = roles[i]; members[i].IsAlive = true; }
            room.Round = 1; room.Phase = RoomPhase.Night; room.WinningSide = null;
            room.DeadlineAt = DateTimeOffset.UtcNow.AddSeconds(room.NightSeconds);
            await db.SaveChangesAsync(ct);
            foreach (var member in members)
                await hub.Clients.Group(UserGroup(member.PlayerId)).SendAsync("YourRole", new { room.Code, round = room.Round, role = member.Role }, ct);
            await PublishAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<GameResultResponse> ResultsAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct);
        _ = await GetMemberAsync(room.Id, playerId, ct);
        if (room.Phase != RoomPhase.Finished) throw new DomainException(409, "Game results are available after the game ends.");
        var players = await db.RoomMembers.Where(x => x.RoomId == room.Id && x.Role != null)
            .OrderBy(x => x.JoinedAt)
            .Select(x => new ResultPlayerResponse(x.PlayerId, x.Player!.DisplayName, x.Role!.Value, x.IsAlive))
            .ToListAsync(ct);
        return new(ToRoom(room), players);
    }

    public async Task<GameStateResponse> StateAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var member = await GetMemberAsync(room.Id, playerId, ct);
        var members = await PublicMembersAsync(room.Id, ct);
        var myAction = await db.Actions.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.Round == room.Round && x.ActorId == playerId && x.Kind == ActionFor(member.Role), ct);
        var investigation = await db.Actions.Where(x => x.RoomId == room.Id && x.ActorId == playerId && x.Kind == ActionKind.DetectiveInvestigate)
            .OrderByDescending(x => x.Round).Select(x => (bool?)x.InvestigatedAsMafia).FirstOrDefaultAsync(ct);
        var vote = await db.Ballots.Where(x => x.RoomId == room.Id && x.Round == room.Round && x.VoterId == playerId)
            .Select(x => x.TargetId).FirstOrDefaultAsync(ct);
        var teammates = member.Role == PlayerRole.Mafia && member.IsAlive
            ? await db.RoomMembers.Where(x => x.RoomId == room.Id && x.IsAlive && x.Role == PlayerRole.Mafia && x.PlayerId != playerId)
                .OrderBy(x => x.JoinedAt).Select(x => new PlayerResponse(x.PlayerId, x.Player!.DisplayName, x.IsHost, x.IsConnected, x.IsAlive)).ToListAsync(ct)
            : [];
        return new(ToRoom(room), members, member.Role,
            member.IsAlive, myAction?.TargetId, investigation, vote, teammates);
    }

    public async Task<GameStateResponse> ActAtNightAsync(string code, Guid playerId, TargetActionRequest request, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct);
            if (room.Phase != RoomPhase.Night) throw new DomainException(409, "Night actions are closed.");
            var actor = await GetMemberAsync(room.Id, playerId, ct);
            if (!actor.IsAlive) throw new DomainException(403, "Eliminated players cannot act.");
            var kind = ActionFor(actor.Role);
            if (kind is null) throw new DomainException(403, "Your role has no night action.");
            var target = await GetMemberAsync(room.Id, request.TargetUserId, ct);
            if (!target.IsAlive) throw new DomainException(400, "Target must be alive.");
            if (kind == ActionKind.MafiaTarget && target.Role == PlayerRole.Mafia)
                throw new DomainException(400, "Mafia cannot target another mafia player.");
            if (kind != ActionKind.DoctorProtect && target.PlayerId == playerId)
                throw new DomainException(400, "You cannot target yourself.");
            var action = await db.Actions.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.Round == room.Round && x.ActorId == playerId && x.Kind == kind, ct);
            if (action is null)
            {
                action = new GameAction { Id = Guid.NewGuid(), RoomId = room.Id, ActorId = playerId, Kind = kind.Value, Round = room.Round, TargetId = target.PlayerId };
                db.Actions.Add(action);
            }
            else action.TargetId = target.PlayerId;
            if (kind == ActionKind.DetectiveInvestigate) action.InvestigatedAsMafia = target.Role == PlayerRole.Mafia;
            await db.SaveChangesAsync(ct);
            if (await AllNightActionsSubmittedAsync(room, ct)) await ResolveNightAsync(room, ct);
            await PublishAsync(room, ct);
            return await StateAsync(code, playerId, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<GameStateResponse> VoteAsync(string code, Guid playerId, VoteRequest request, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            room = await FindRoomAsync(code, ct);
            if (room.Phase != RoomPhase.Voting) throw new DomainException(409, "Voting is not open.");
            var voter = await GetMemberAsync(room.Id, playerId, ct);
            if (!voter.IsAlive) throw new DomainException(403, "Eliminated players cannot vote.");
            if (request.TargetUserId is Guid targetId)
            {
                var target = await GetMemberAsync(room.Id, targetId, ct);
                if (!target.IsAlive) throw new DomainException(400, "Target must be alive.");
                if (targetId == playerId) throw new DomainException(400, "You cannot vote for yourself.");
            }
            var ballot = await db.Ballots.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.Round == room.Round && x.VoterId == playerId, ct);
            if (ballot is null) db.Ballots.Add(new Ballot { Id = Guid.NewGuid(), RoomId = room.Id, VoterId = playerId, Round = room.Round, TargetId = request.TargetUserId });
            else ballot.TargetId = request.TargetUserId;
            await db.SaveChangesAsync(ct);
            if (await db.Ballots.CountAsync(x => x.RoomId == room.Id && x.Round == room.Round, ct) >= await db.RoomMembers.CountAsync(x => x.RoomId == room.Id && x.IsAlive, ct))
                await ResolveVoteAsync(room, ct);
            await PublishAsync(room, ct);
            return await StateAsync(code, playerId, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<ChatMessageResponse> SendMessageAsync(string code, Guid playerId, SendMessageRequest request, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var sender = await GetMemberAsync(room.Id, playerId, ct);
        if (!sender.IsAlive) throw new DomainException(403, "Eliminated players cannot send messages.");
        var text = (request.Text ?? string.Empty).Trim();
        if (text.Length is < 1 or > 500) throw new DomainException(400, "Message must contain 1 to 500 characters.");
        var allowed = request.Channel == ChatChannel.Public && room.Phase == RoomPhase.Day
            || request.Channel == ChatChannel.Mafia && room.Phase == RoomPhase.Night && sender.Role == PlayerRole.Mafia;
        if (!allowed) throw new DomainException(403, "This chat is not available to your role in the current phase.");
        var message = new ChatMessage
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            SenderId = playerId,
            Round = room.Round,
            Phase = room.Phase,
            Channel = request.Channel,
            Text = text
        };
        db.Messages.Add(message); await db.SaveChangesAsync(ct);
        var response = new ChatMessageResponse(message.Id, playerId,
            (await db.Players.FindAsync([playerId], ct))!.DisplayName, text, message.Channel, message.Round, message.Phase, message.SentAt);
        if (request.Channel == ChatChannel.Mafia)
        {
            var recipients = await db.RoomMembers.Where(x => x.RoomId == room.Id && x.IsAlive && x.IsConnected && x.Role == PlayerRole.Mafia)
                .Select(x => x.PlayerId.ToString()).ToListAsync(ct);
            await hub.Clients.Users(recipients).SendAsync("ChatMessage", response, ct);
        }
        else
        {
            await hub.Clients.Group(Group(code)).SendAsync("ChatMessage", response, ct);
        }
        return response;
    }

    public async Task<IReadOnlyList<ChatMessageResponse>> MessagesAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var member = await GetMemberAsync(room.Id, playerId, ct);
        var query = db.Messages.Where(x => x.RoomId == room.Id && x.Round == room.Round && x.Channel == ChatChannel.Public);
        if (member.Role == PlayerRole.Mafia && member.IsAlive)
            query = db.Messages.Where(x => x.RoomId == room.Id && x.Round == room.Round);
        return await query.OrderBy(x => x.SentAt).Take(200).Select(x => new ChatMessageResponse(
            x.Id, x.SenderId, x.Sender!.DisplayName, x.Text, x.Channel, x.Round, x.Phase, x.SentAt)).ToListAsync(ct);
    }

    public async Task<PlayerRole?> JoinHubAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await FindRoomAsync(code, ct); var member = await GetMemberAsync(room.Id, playerId, ct);
        member.IsConnected = true; member.LastSeenAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct);
        await PublishAsync(room, ct);
        return member.Role;
    }

    public async Task DisconnectAsync(string code, Guid playerId, CancellationToken ct)
    {
        var room = await db.Rooms.SingleOrDefaultAsync(x => x.Code == code, ct);
        if (room is null) return;
        var gate = Gate(room.Id); await gate.WaitAsync(ct);
        try
        {
            var member = await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.PlayerId == playerId, ct);
            if (member is null) return;
            member.IsConnected = false;
            await db.SaveChangesAsync(ct);
            await TransferHostOrDeleteAsync(room, ct);
            if (await db.Rooms.AnyAsync(x => x.Id == room.Id, ct)) await PublishAsync(room, ct);
        }
        finally { gate.Release(); }
    }

    public async Task AdvanceExpiredAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var stale = await db.RoomMembers.Where(x => x.IsConnected && x.LastSeenAt < now.AddSeconds(-45))
            .Select(x => new { x.RoomId, x.PlayerId }).Take(100).ToListAsync(ct);
        foreach (var group in stale.GroupBy(x => x.RoomId))
        {
            var gate = Gate(group.Key);
            if (!await gate.WaitAsync(0, ct)) continue;
            try
            {
                var room = await db.Rooms.SingleOrDefaultAsync(x => x.Id == group.Key, ct);
                if (room is null) continue;
                foreach (var row in group)
                {
                    var member = await db.RoomMembers.FindAsync([row.RoomId, row.PlayerId], ct);
                    if (member is not null && member.IsConnected && member.LastSeenAt < now.AddSeconds(-45)) member.IsConnected = false;
                }
                await db.SaveChangesAsync(ct);
                await TransferHostOrDeleteAsync(room, ct);
                if (await db.Rooms.AnyAsync(x => x.Id == room.Id, ct)) await PublishAsync(room, ct);
            }
            finally { gate.Release(); }
        }
        var due = await db.Rooms.Where(x => x.DeadlineAt != null && x.DeadlineAt <= now && x.Phase != RoomPhase.Lobby && x.Phase != RoomPhase.Finished)
            .Select(x => new { x.Id, x.Code }).Take(100).ToListAsync(ct);
        foreach (var row in due)
        {
            var gate = Gate(row.Id); if (!await gate.WaitAsync(0, ct)) continue;
            try
            {
                var room = await db.Rooms.SingleOrDefaultAsync(x => x.Id == row.Id, ct); if (room is null || room.DeadlineAt > now) continue;
                if (room.Phase == RoomPhase.Day) { room.Phase = RoomPhase.Voting; room.DeadlineAt = now.AddSeconds(room.VotingSeconds); await db.SaveChangesAsync(ct); }
                else if (room.Phase == RoomPhase.Night) await ResolveNightAsync(room, ct);
                else if (room.Phase == RoomPhase.Voting) await ResolveVoteAsync(room, ct);
                await PublishAsync(room, ct);
            }
            finally { gate.Release(); }
        }
    }

    private async Task ResolveNightAsync(GameRoom room, CancellationToken ct)
    {
        var actions = await db.Actions.Where(x => x.RoomId == room.Id && x.Round == room.Round).ToListAsync(ct);
        var attacks = actions.Where(x => x.Kind == ActionKind.MafiaTarget).GroupBy(x => x.TargetId).OrderByDescending(x => x.Count()).ToList();
        var protectedIds = actions.Where(x => x.Kind == ActionKind.DoctorProtect).Select(x => x.TargetId).ToHashSet();
        if (attacks.Count > 0 && (attacks.Count == 1 || attacks[0].Count() > attacks[1].Count()) && !protectedIds.Contains(attacks[0].Key))
        {
            var victim = await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.PlayerId == attacks[0].Key && x.IsAlive, ct);
            if (victim is not null) victim.IsAlive = false;
        }
        await db.SaveChangesAsync(ct);
        if (await CheckWinnerAsync(room, ct)) return;
        room.Phase = RoomPhase.Day; room.DeadlineAt = DateTimeOffset.UtcNow.AddSeconds(room.DaySeconds);
        await db.SaveChangesAsync(ct);
    }

    private async Task ResolveVoteAsync(GameRoom room, CancellationToken ct)
    {
        var votes = await db.Ballots.Where(x => x.RoomId == room.Id && x.Round == room.Round && x.TargetId != null)
            .GroupBy(x => x.TargetId).Select(g => new { Target = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).ToListAsync(ct);
        if (votes.Count > 0 && (votes.Count == 1 || votes[0].Count > votes[1].Count))
        {
            var player = await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == room.Id && x.PlayerId == votes[0].Target && x.IsAlive, ct);
            if (player is not null) player.IsAlive = false;
        }
        await db.SaveChangesAsync(ct);
        if (await CheckWinnerAsync(room, ct)) return;
        room.Round++; room.Phase = RoomPhase.Night; room.DeadlineAt = DateTimeOffset.UtcNow.AddSeconds(room.NightSeconds);
        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> CheckWinnerAsync(GameRoom room, CancellationToken ct)
    {
        var alive = await db.RoomMembers.Where(x => x.RoomId == room.Id && x.IsAlive).ToListAsync(ct);
        var mafia = alive.Count(x => x.Role == PlayerRole.Mafia); var citizens = alive.Count - mafia;
        if (mafia == 0 || mafia >= citizens)
        {
            room.Phase = RoomPhase.Finished; room.WinningSide = mafia == 0 ? "Citizens" : "Mafia"; room.DeadlineAt = null;
            await db.SaveChangesAsync(ct); return true;
        }
        return false;
    }

    private async Task<bool> AllNightActionsSubmittedAsync(GameRoom room, CancellationToken ct)
    {
        var required = await db.RoomMembers.CountAsync(x => x.RoomId == room.Id && x.IsAlive &&
            (x.Role == PlayerRole.Mafia || x.Role == PlayerRole.Doctor || x.Role == PlayerRole.Detective), ct);
        return await db.Actions.CountAsync(x => x.RoomId == room.Id && x.Round == room.Round, ct) >= required;
    }

    private static ActionKind? ActionFor(PlayerRole? role) => role switch
    {
        PlayerRole.Mafia => ActionKind.MafiaTarget,
        PlayerRole.Doctor => ActionKind.DoctorProtect,
        PlayerRole.Detective => ActionKind.DetectiveInvestigate,
        _ => null
    };

    private async Task<RoomDetailsResponse> DetailsAsync(GameRoom room, CancellationToken ct) =>
        new(ToRoom(room), await PublicMembersAsync(room.Id, ct));

    private async Task<RoomDetailsResponse> PublishAndReturnAsync(GameRoom room, CancellationToken ct)
    {
        await PublishAsync(room, ct); return await DetailsAsync(room, ct);
    }

    private async Task PublishAsync(GameRoom room, CancellationToken ct) =>
        await hub.Clients.Group(Group(room.Code)).SendAsync("RoomUpdated", await DetailsAsync(room, ct), ct);

    private async Task<IReadOnlyList<PlayerResponse>> PublicMembersAsync(Guid roomId, CancellationToken ct) =>
        await db.RoomMembers.Where(x => x.RoomId == roomId).OrderBy(x => x.JoinedAt)
            .Select(x => new PlayerResponse(x.PlayerId, x.Player!.DisplayName, x.IsHost, x.IsConnected, x.IsAlive)).ToListAsync(ct);

    private async Task<RoomMember> GetMemberAsync(Guid roomId, Guid playerId, CancellationToken ct) =>
        await db.RoomMembers.SingleOrDefaultAsync(x => x.RoomId == roomId && x.PlayerId == playerId, ct)
        ?? throw new DomainException(403, "You are not a member of this room.");

    private async Task<GameRoom> FindRoomAsync(string code, CancellationToken ct) =>
        await db.Rooms.SingleOrDefaultAsync(x => x.Code == code.Trim().ToUpperInvariant(), ct)
        ?? throw new DomainException(404, "Room not found.");

    private static RoomResponse ToRoom(GameRoom room) => new(room.Code, room.HostPlayerId,
        new(room.MafiaCount, room.DoctorCount, room.DetectiveCount, room.NightSeconds, room.DaySeconds, room.VotingSeconds),
        room.Phase, room.Round, room.CreatedAt, room.DeadlineAt, room.WinningSide);

    private static void RequireHost(GameRoom room, Guid playerId)
    {
        if (room.HostPlayerId != playerId) throw new DomainException(403, "Only the host can do this.");
    }

    private static SemaphoreSlim Gate(Guid roomId) => RoomGates.GetOrAdd(roomId, _ => new SemaphoreSlim(1, 1));
    public static string Group(string code) => $"room:{code.ToUpperInvariant()}";
    public static string UserGroup(Guid playerId) => $"user:{playerId}";
    private static string NormalizeName(string value) => string.Join(' ', value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static void ValidateSettings(CreateRoomRequest request)
    {
        if (request.MaxPlayers is < 5 or > 15) throw new DomainException(400, "MaxPlayers must be between 5 and 15.");
        if (request.MafiaCount < 1 || request.DoctorCount < 0 || request.DetectiveCount < 0 || request.MafiaCount + request.DoctorCount + request.DetectiveCount >= request.MaxPlayers)
            throw new DomainException(400, "Role settings must leave at least one citizen and include at least one mafia.");
        if (request.NightSeconds is < 15 or > 180 || request.DaySeconds is < 30 or > 600 || request.VotingSeconds is < 15 or > 180)
            throw new DomainException(400, "Phase durations are outside the supported range.");
    }

    private async Task<string> NewCodeAsync(CancellationToken ct)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var code = string.Concat(Enumerable.Range(0, 4).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]));
            if (!await db.Rooms.AnyAsync(x => x.Code == code, ct)) return code;
        }
        throw new DomainException(503, "Could not reserve a room code. Please retry.");
    }

    private async Task TransferHostOrDeleteAsync(GameRoom room, CancellationToken ct)
    {
        var members = await db.RoomMembers.Where(x => x.RoomId == room.Id).OrderBy(x => x.JoinedAt).ToListAsync(ct);
        if (members.Count == 0)
        {
            db.Messages.RemoveRange(db.Messages.Where(x => x.RoomId == room.Id));
            db.Actions.RemoveRange(db.Actions.Where(x => x.RoomId == room.Id));
            db.Ballots.RemoveRange(db.Ballots.Where(x => x.RoomId == room.Id));
            db.Rooms.Remove(room);
            await db.SaveChangesAsync(ct);
            return;
        }
        if (members.Any(x => x.PlayerId == room.HostPlayerId && x.IsConnected)) return;
        var next = members.FirstOrDefault(x => x.IsConnected) ?? members[0];
        foreach (var member in members) member.IsHost = member.PlayerId == next.PlayerId;
        room.HostPlayerId = next.PlayerId;
        await db.SaveChangesAsync(ct);
    }
}
