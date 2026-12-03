using JwtAuth.Domain.Entities;

namespace JwtAuth.Domain.Game;

public static class GameEngine
{
    public const int MinimumPlayers = 5;
    public const int MaximumPlayers = 12;

    public static GameState CreateGame(
        string roomCode,
        string hostUserId,
        int maxPlayers = MaximumPlayers,
        DateTime? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            throw new GameRuleException("invalid_room_code", "A room code is required.");
        }

        if (string.IsNullOrWhiteSpace(hostUserId))
        {
            throw new GameRuleException("invalid_user", "A host user is required.");
        }

        if (maxPlayers is < MinimumPlayers or > MaximumPlayers)
        {
            throw new GameRuleException("invalid_player_limit", $"Room capacity must be between {MinimumPlayers} and {MaximumPlayers} players.");
        }

        var game = new GameState(Guid.NewGuid(), roomCode, hostUserId, maxPlayers, nowUtc ?? DateTime.UtcNow);
        game.MutablePlayers.Add(new GamePlayer(Guid.NewGuid(), hostUserId, nowUtc ?? DateTime.UtcNow));
        return game;
    }

    public static GamePlayer JoinGame(GameState game, string userId, DateTime? joinedAtUtc = null)
    {
        EnsurePhase(game, GamePhase.Lobby);
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new GameRuleException("invalid_user", "A user is required to join the room.");
        }

        if (game.MutablePlayers.Any(player => player.UserId == userId))
        {
            throw new GameRuleException("already_in_room", "This user is already in the room.");
        }

        if (game.MutablePlayers.Count >= game.MaxPlayers)
        {
            throw new GameRuleException("room_full", "The room is full.");
        }

        var player = new GamePlayer(Guid.NewGuid(), userId, joinedAtUtc ?? DateTime.UtcNow);
        game.MutablePlayers.Add(player);
        return player;
    }

    public static void LeaveLobby(GameState game, string userId)
    {
        EnsurePhase(game, GamePhase.Lobby);
        var player = game.MutablePlayers.SingleOrDefault(candidate => candidate.UserId == userId)
            ?? throw new GameRuleException("player_not_found", "The user is not in this room.");

        game.MutablePlayers.Remove(player);
        TransferHostIfNeeded(game, userId);
    }

    public static void ExpireDisconnectedPlayer(GameState game, string userId, DateTime nowUtc)
    {
        if (game.Phase == GamePhase.Lobby)
        {
            var lobbyPlayer = game.MutablePlayers.SingleOrDefault(player => player.UserId == userId);
            if (lobbyPlayer is not null)
            {
                game.MutablePlayers.Remove(lobbyPlayer);
                TransferHostIfNeeded(game, userId);
            }
            return;
        }

        if (game.Phase == GamePhase.Ended)
        {
            return;
        }

        var player = game.MutablePlayers.SingleOrDefault(candidate => candidate.UserId == userId);
        if (player is null || !player.IsAlive)
        {
            return;
        }

        Eliminate(player, game.Round);
        TransferHostIfNeeded(game, userId);
        FinishIfThereIsAWinner(game, nowUtc);
    }

    public static void StartGame(
        GameState game,
        string actorUserId,
        GameRoleDistribution? distribution = null,
        Random? random = null,
        DateTime? nowUtc = null)
    {
        EnsurePhase(game, GamePhase.Lobby);
        if (game.HostUserId != actorUserId)
        {
            throw new GameRuleException("host_only", "Only the room host can start the game.");
        }

        if (game.MutablePlayers.Count < MinimumPlayers)
        {
            throw new GameRuleException("not_enough_players", $"At least {MinimumPlayers} players are required to start.");
        }

        var roleDistribution = distribution ?? new GameRoleDistribution();
        roleDistribution.Validate();
        var roles = CreateRoleSet(game.MutablePlayers.Count, roleDistribution);
        Shuffle(roles, random);

        for (var index = 0; index < game.MutablePlayers.Count; index++)
        {
            game.MutablePlayers[index].Role = roles[index];
        }

        game.Round = 1;
        game.StartedAtUtc = nowUtc ?? DateTime.UtcNow;
        game.Phase = GamePhase.Night;
    }

    public static NightActionResult SubmitNightAction(
        GameState game,
        Guid actorPlayerId,
        Guid targetPlayerId,
        bool preventConsecutiveDoctorProtection = true)
    {
        EnsurePhase(game, GamePhase.Night);
        var actor = FindAlivePlayer(game, actorPlayerId);
        var target = FindAlivePlayer(game, targetPlayerId);

        if (actor.Id == target.Id && actor.Role != GameRole.Doctor)
        {
            throw new GameRuleException("invalid_target", "You cannot target yourself with this night action.");
        }

        switch (actor.Role)
        {
            case GameRole.Mafia when target.Team == GameTeam.Mafia:
                throw new GameRuleException("invalid_target", "Mafia cannot target another Mafia player.");
            case GameRole.Mafia:
            case GameRole.Doctor:
            case GameRole.Detective:
                break;
            default:
                throw new GameRuleException("role_cannot_act", "This role cannot submit a night action.");
        }

        if (actor.Role == GameRole.Doctor && preventConsecutiveDoctorProtection &&
            game.PreviousDoctorTargetId == targetPlayerId)
        {
            throw new GameRuleException("repeated_protection", "The Doctor cannot protect the same player on consecutive nights.");
        }

        if (game.NightActions.ContainsKey(actorPlayerId))
        {
            throw new GameRuleException("action_already_submitted", "This player has already submitted a night action.");
        }

        game.NightActions.Add(actorPlayerId, targetPlayerId);
        bool? detectiveResult = actor.Role == GameRole.Detective ? target.Role == GameRole.Mafia : null;
        return new NightActionResult(AreAllNightActionsSubmitted(game), detectiveResult);
    }

    public static bool AreAllNightActionsSubmitted(GameState game)
    {
        if (game.Phase != GamePhase.Night)
        {
            return false;
        }

        return GetNightActors(game).All(player => game.NightActions.ContainsKey(player.Id));
    }

    public static NightResolution ResolveNight(
        GameState game,
        bool revealEliminatedRole = true,
        DateTime? nowUtc = null)
    {
        EnsurePhase(game, GamePhase.Night);
        var mafiaVotes = game.MutablePlayers
            .Where(player => player.IsAlive && player.Role == GameRole.Mafia && game.NightActions.ContainsKey(player.Id))
            .Select(player => game.NightActions[player.Id])
            .GroupBy(targetId => targetId)
            .Select(group => new { TargetId = group.Key, Votes = group.Count() })
            .OrderByDescending(group => group.Votes)
            .ToArray();

        var livingMafiaCount = game.MutablePlayers.Count(player => player.IsAlive && player.Role == GameRole.Mafia);
        var requiredMafiaVotes = livingMafiaCount / 2 + 1;
        Guid? victimId = mafiaVotes.Length > 0 && mafiaVotes[0].Votes >= requiredMafiaVotes &&
                         (mafiaVotes.Length == 1 || mafiaVotes[0].Votes > mafiaVotes[1].Votes)
            ? mafiaVotes[0].TargetId
            : null;

        var doctor = game.MutablePlayers.SingleOrDefault(player => player.IsAlive && player.Role == GameRole.Doctor);
        var doctorTargetId = doctor is not null && game.NightActions.TryGetValue(doctor.Id, out var savedTargetId)
            ? savedTargetId
            : (Guid?)null;
        game.PreviousDoctorTargetId = doctorTargetId;

        GamePlayer? eliminated = null;
        if (victimId is not null && victimId != doctorTargetId)
        {
            eliminated = game.MutablePlayers.SingleOrDefault(player => player.Id == victimId && player.IsAlive);
            if (eliminated is not null)
            {
                Eliminate(eliminated, game.Round);
            }
        }

        game.NightActions.Clear();
        FinishIfThereIsAWinner(game, nowUtc ?? DateTime.UtcNow);
        if (game.Phase != GamePhase.Ended)
        {
            game.Phase = GamePhase.DayResults;
        }

        return new NightResolution(
            eliminated?.Id,
            revealEliminatedRole ? eliminated?.Role : null,
            game.Phase == GamePhase.Ended,
            game.WinnerTeam);
    }

    public static void StartDayDiscussion(GameState game)
    {
        EnsurePhase(game, GamePhase.DayResults);
        game.Phase = GamePhase.DayDiscussion;
    }

    public static void StartVoting(GameState game)
    {
        EnsurePhase(game, GamePhase.DayDiscussion);
        game.Votes.Clear();
        game.Phase = GamePhase.Voting;
    }

    public static void CastVote(GameState game, Guid voterPlayerId, Guid targetPlayerId)
    {
        EnsurePhase(game, GamePhase.Voting);
        var voter = FindAlivePlayer(game, voterPlayerId);
        var target = FindAlivePlayer(game, targetPlayerId);
        if (voter.Id == target.Id)
        {
            throw new GameRuleException("self_vote_not_allowed", "Players cannot vote for themselves.");
        }

        game.Votes[voterPlayerId] = targetPlayerId;
    }

    public static void RemoveVote(GameState game, Guid voterPlayerId)
    {
        EnsurePhase(game, GamePhase.Voting);
        _ = FindAlivePlayer(game, voterPlayerId);
        game.Votes.Remove(voterPlayerId);
    }

    public static bool AreAllLivingPlayersVoted(GameState game)
    {
        return game.Phase == GamePhase.Voting &&
               game.MutablePlayers.Where(player => player.IsAlive).All(player => game.Votes.ContainsKey(player.Id));
    }

    public static VoteSnapshot GetVoteSnapshot(GameState game) => new(
        game.Votes.Values.GroupBy(target => target).ToDictionary(group => group.Key, group => group.Count()),
        game.Votes.Keys.ToArray());

    public static VoteResolution ResolveVoting(GameState game, DateTime? nowUtc = null)
    {
        EnsurePhase(game, GamePhase.Voting);
        var aliveCount = game.MutablePlayers.Count(player => player.IsAlive);
        var tallies = game.MutablePlayers
            .Where(player => player.IsAlive && game.Votes.ContainsKey(player.Id))
            .Select(player => game.Votes[player.Id])
            .GroupBy(targetId => targetId)
            .Select(group => new { TargetId = group.Key, Votes = group.Count() })
            .OrderByDescending(group => group.Votes)
            .ToArray();

        GamePlayer? eliminated = null;
        if (tallies.Length > 0 && tallies[0].Votes > aliveCount / 2 &&
            (tallies.Length == 1 || tallies[0].Votes > tallies[1].Votes))
        {
            eliminated = game.MutablePlayers.SingleOrDefault(player => player.Id == tallies[0].TargetId && player.IsAlive);
            if (eliminated is not null)
            {
                Eliminate(eliminated, game.Round);
            }
        }

        game.Votes.Clear();
        FinishIfThereIsAWinner(game, nowUtc ?? DateTime.UtcNow);
        if (game.Phase != GamePhase.Ended)
        {
            game.Round++;
            game.Phase = GamePhase.Night;
        }

        return new VoteResolution(eliminated?.Id, game.Phase == GamePhase.Ended, game.WinnerTeam);
    }

    private static List<GameRole> CreateRoleSet(int playerCount, GameRoleDistribution distribution)
    {
        var mafiaCount = Math.Max(distribution.MinimumMafia, playerCount / distribution.MafiaDivisor);
        if (mafiaCount >= playerCount)
        {
            throw new GameRuleException("invalid_role_distribution", "The role distribution leaves no players for the Citizens team.");
        }

        var roles = Enumerable.Repeat(GameRole.Mafia, mafiaCount).ToList();
        if (playerCount >= distribution.SpecialRolesMinimumPlayers)
        {
            if (distribution.IncludeDoctor)
            {
                roles.Add(GameRole.Doctor);
            }

            if (distribution.IncludeDetective)
            {
                roles.Add(GameRole.Detective);
            }
        }

        if (roles.Count > playerCount)
        {
            throw new GameRuleException("invalid_role_distribution", "The role distribution exceeds the room capacity.");
        }

        roles.AddRange(Enumerable.Repeat(GameRole.Citizen, playerCount - roles.Count));
        return roles;
    }

    private static void Shuffle<T>(IList<T> items, Random? random)
    {
        for (var index = items.Count - 1; index > 0; index--)
        {
            var swapIndex = random?.Next(index + 1) ?? System.Security.Cryptography.RandomNumberGenerator.GetInt32(index + 1);
            (items[index], items[swapIndex]) = (items[swapIndex], items[index]);
        }
    }

    private static IEnumerable<GamePlayer> GetNightActors(GameState game)
    {
        return game.MutablePlayers.Where(player => player.IsAlive && player.Role is
            GameRole.Mafia or GameRole.Doctor or GameRole.Detective);
    }

    private static GamePlayer FindAlivePlayer(GameState game, Guid playerId)
    {
        var player = game.MutablePlayers.SingleOrDefault(candidate => candidate.Id == playerId);
        if (player is null)
        {
            throw new GameRuleException("player_not_found", "The player does not belong to this game.");
        }

        if (!player.IsAlive)
        {
            throw new GameRuleException("player_is_dead", "Eliminated players cannot perform this action.");
        }

        return player;
    }

    private static void EnsurePhase(GameState game, GamePhase expectedPhase)
    {
        if (game.Phase != expectedPhase)
        {
            throw new GameRuleException("wrong_phase", $"This action is not allowed during {game.Phase}.");
        }
    }

    private static void Eliminate(GamePlayer player, int round)
    {
        player.IsAlive = false;
        player.EliminatedInRound = round;
    }

    private static void TransferHostIfNeeded(GameState game, string departingUserId)
    {
        if (game.HostUserId != departingUserId)
        {
            return;
        }

        var nextHost = game.MutablePlayers
            .Where(player => player.UserId != departingUserId && player.IsAlive)
            .OrderBy(player => player.JoinedAtUtc)
            .ThenBy(player => player.Id)
            .FirstOrDefault();
        if (nextHost is not null)
        {
            game.HostUserId = nextHost.UserId;
        }
    }

    private static void FinishIfThereIsAWinner(GameState game, DateTime nowUtc)
    {
        var mafiaCount = game.MutablePlayers.Count(player => player.IsAlive && player.Team == GameTeam.Mafia);
        var citizensCount = game.MutablePlayers.Count(player => player.IsAlive && player.Team == GameTeam.Citizens);
        if (mafiaCount == 0)
        {
            game.WinnerTeam = GameTeam.Citizens;
        }
        else if (mafiaCount >= citizensCount)
        {
            game.WinnerTeam = GameTeam.Mafia;
        }
        else
        {
            return;
        }

        game.Phase = GamePhase.Ended;
        game.EndedAtUtc = nowUtc;
        foreach (var player in game.MutablePlayers)
        {
            player.IsWinner = player.IsAlive && player.Team == game.WinnerTeam;
        }
    }
}
