using JwtAuth.Domain.Entities;
using JwtAuth.Domain.Game;

namespace JwtAuth.Domain.Tests;

public sealed class GameEngineTests
{
    [Fact]
    public void StartGame_WithFivePlayers_AssignsOneMafiaAndNoSpecialRoles()
    {
        var game = CreateStartedGame(5);

        Assert.Equal(1, game.Players.Count(player => player.Role == GameRole.Mafia));
        Assert.Equal(4, game.Players.Count(player => player.Role == GameRole.Citizen));
        Assert.DoesNotContain(game.Players, player => player.Role is GameRole.Doctor or GameRole.Detective);
        Assert.Equal(GamePhase.Night, game.Phase);
        Assert.Equal(1, game.Round);
    }

    [Fact]
    public void StartGame_WithSixPlayers_AssignsMafiaDoctorAndDetective()
    {
        var game = CreateStartedGame(6);

        Assert.Equal(1, game.Players.Count(player => player.Role == GameRole.Mafia));
        Assert.Equal(1, game.Players.Count(player => player.Role == GameRole.Doctor));
        Assert.Equal(1, game.Players.Count(player => player.Role == GameRole.Detective));
        Assert.Equal(3, game.Players.Count(player => player.Role == GameRole.Citizen));
    }

    [Fact]
    public void StartGame_UsesConfiguredRoleDistribution()
    {
        var game = CreateStartedGame(8, new GameRoleDistribution
        {
            MafiaDivisor = 3,
            IncludeDoctor = false,
            IncludeDetective = false
        });

        Assert.Equal(2, game.Players.Count(player => player.Role == GameRole.Mafia));
        Assert.Equal(6, game.Players.Count(player => player.Role == GameRole.Citizen));
    }

    [Fact]
    public void ResolveNight_DoesNotEliminateWhenMafiaVotesLackMajority()
    {
        var game = CreateLobby(8);
        GameEngine.StartGame(game, "host", new GameRoleDistribution
        {
            MafiaDivisor = 2,
            SpecialRolesMinimumPlayers = 20
        }, new Random(42), Now);

        var mafiaPlayers = game.Players.Where(player => player.Role == GameRole.Mafia).ToArray();
        var targets = game.Players.Where(player => player.Role == GameRole.Citizen).Take(2).ToArray();
        GameEngine.SubmitNightAction(game, mafiaPlayers[0].Id, targets[0].Id);
        GameEngine.SubmitNightAction(game, mafiaPlayers[1].Id, targets[0].Id);
        GameEngine.SubmitNightAction(game, mafiaPlayers[2].Id, targets[1].Id);
        GameEngine.SubmitNightAction(game, mafiaPlayers[3].Id, targets[1].Id);

        var result = GameEngine.ResolveNight(game);

        Assert.Null(result.EliminatedPlayerId);
        Assert.All(targets, target => Assert.True(target.IsAlive));
    }

    [Fact]
    public void StartGame_RequiresHostAndAtLeastFivePlayers()
    {
        var game = CreateLobby(4);

        var notHost = Assert.Throws<GameRuleException>(() => GameEngine.StartGame(game, "player-1"));
        Assert.Equal("host_only", notHost.Code);

        var tooFewPlayers = Assert.Throws<GameRuleException>(() => GameEngine.StartGame(game, "host"));
        Assert.Equal("not_enough_players", tooFewPlayers.Code);
    }

    [Fact]
    public void ResolveNight_TransitionsToDayResultsAndCanHideEliminatedRole()
    {
        var game = CreateStartedGame(8);
        var victim = PlayerWithRole(game, GameRole.Citizen);
        SubmitNightActions(game, victim.Id, game.Players.Single(player => player.Role == GameRole.Doctor).Id);

        var result = GameEngine.ResolveNight(game, revealEliminatedRole: false, Now.AddMinutes(1));

        Assert.Equal(victim.Id, result.EliminatedPlayerId);
        Assert.Null(result.RevealedRole);
        Assert.False(result.GameEnded);
        Assert.False(victim.IsAlive);
        Assert.Equal(1, victim.EliminatedInRound);
        Assert.Equal(GamePhase.DayResults, game.Phase);

        GameEngine.StartDayDiscussion(game);
        GameEngine.StartVoting(game);
        Assert.Equal(GamePhase.Voting, game.Phase);
    }

    [Fact]
    public void DoctorProtectionPreventsNightElimination()
    {
        var game = CreateStartedGame(6);
        var victim = PlayerWithRole(game, GameRole.Citizen);
        SubmitNightActions(game, victim.Id, victim.Id);

        var result = GameEngine.ResolveNight(game);

        Assert.Null(result.EliminatedPlayerId);
        Assert.True(victim.IsAlive);
        Assert.Equal(victim.Id, game.PreviousDoctorTargetId);
        Assert.Equal(GamePhase.DayResults, game.Phase);
    }

    [Fact]
    public void Doctor_CannotRepeatProtectionOnTheNextNight()
    {
        var game = CreateStartedGame(8);
        var victim = PlayerWithRole(game, GameRole.Citizen);
        var doctor = PlayerWithRole(game, GameRole.Doctor);
        SubmitNightActions(game, victim.Id, victim.Id);
        GameEngine.ResolveNight(game);
        GameEngine.StartDayDiscussion(game);
        GameEngine.StartVoting(game);
        GameEngine.ResolveVoting(game);

        var error = Assert.Throws<GameRuleException>(() =>
            GameEngine.SubmitNightAction(game, doctor.Id, victim.Id));

        Assert.Equal("repeated_protection", error.Code);
    }

    [Fact]
    public void Doctor_CanRepeatProtectionWhenRuleIsDisabled()
    {
        var game = CreateStartedGame(8);
        var victim = PlayerWithRole(game, GameRole.Citizen);
        var doctor = PlayerWithRole(game, GameRole.Doctor);
        SubmitNightActions(game, victim.Id, victim.Id);
        GameEngine.ResolveNight(game);
        GameEngine.StartDayDiscussion(game);
        GameEngine.StartVoting(game);
        GameEngine.ResolveVoting(game);

        var result = GameEngine.SubmitNightAction(game, doctor.Id, victim.Id, preventConsecutiveDoctorProtection: false);

        Assert.Null(result.TargetIsMafia);
    }

    [Fact]
    public void DetectiveReceivesMafiaResultOnlyForTheirOwnAction()
    {
        var game = CreateStartedGame(8);
        var detective = PlayerWithRole(game, GameRole.Detective);
        var mafia = PlayerWithRole(game, GameRole.Mafia);

        var result = GameEngine.SubmitNightAction(game, detective.Id, mafia.Id);

        Assert.True(result.TargetIsMafia);
        Assert.Null(GameEngine.SubmitNightAction(game, PlayerWithRole(game, GameRole.Mafia).Id,
            PlayerWithRole(game, GameRole.Citizen).Id).TargetIsMafia);
    }

    [Fact]
    public void ResolveVoting_EliminatesOnlyAfterStrictMajority()
    {
        var game = CreateStartedGame(8);
        var victim = PlayerWithRole(game, GameRole.Citizen);
        BeginVotingWithoutElimination(game);

        foreach (var voter in game.Players.Where(player => player.IsAlive && player.Id != victim.Id).Take(5))
        {
            GameEngine.CastVote(game, voter.Id, victim.Id);
        }

        var result = GameEngine.ResolveVoting(game);

        Assert.Equal(victim.Id, result.EliminatedPlayerId);
        Assert.False(victim.IsAlive);
        Assert.Equal(GamePhase.Night, game.Phase);
        Assert.Equal(2, game.Round);
    }

    [Fact]
    public void ResolveVoting_TieDoesNotEliminateAnyone()
    {
        var game = CreateStartedGame(8);
        var targets = game.Players.Where(player => player.Role == GameRole.Citizen).Take(2).ToArray();
        BeginVotingWithoutElimination(game);
        var voters = game.Players.Where(player => player.IsAlive && player.Id != targets[0].Id && player.Id != targets[1].Id).Take(6).ToArray();

        foreach (var voter in voters.Take(3))
        {
            GameEngine.CastVote(game, voter.Id, targets[0].Id);
        }

        foreach (var voter in voters.Skip(3))
        {
            GameEngine.CastVote(game, voter.Id, targets[1].Id);
        }

        var result = GameEngine.ResolveVoting(game);

        Assert.Null(result.EliminatedPlayerId);
        Assert.All(targets, target => Assert.True(target.IsAlive));
        Assert.Equal(GamePhase.Night, game.Phase);
    }

    [Fact]
    public void CastVote_RejectsSelfVote()
    {
        var game = CreateStartedGame(8);
        BeginVotingWithoutElimination(game);
        var voter = PlayerWithRole(game, GameRole.Citizen);

        var error = Assert.Throws<GameRuleException>(() => GameEngine.CastVote(game, voter.Id, voter.Id));

        Assert.Equal("self_vote_not_allowed", error.Code);
    }

    [Fact]
    public void EliminatedPlayerCannotSubmitNightAction()
    {
        var game = CreateStartedGame(8);
        var victim = PlayerWithRole(game, GameRole.Citizen);
        BeginVotingWithoutElimination(game);
        foreach (var voter in game.Players.Where(player => player.IsAlive && player.Id != victim.Id).Take(5))
        {
            GameEngine.CastVote(game, voter.Id, victim.Id);
        }
        GameEngine.ResolveVoting(game);

        var error = Assert.Throws<GameRuleException>(() =>
            GameEngine.SubmitNightAction(game, victim.Id, PlayerWithRole(game, GameRole.Mafia).Id));

        Assert.Equal("player_is_dead", error.Code);
    }

    [Fact]
    public void CitizensWinWhenTheLastMafiaIsEliminated()
    {
        var game = CreateStartedGame(6);
        var mafia = PlayerWithRole(game, GameRole.Mafia);
        var citizen = PlayerWithRole(game, GameRole.Citizen);
        BeginVotingWithoutElimination(game);

        foreach (var voter in game.Players.Where(player => player.IsAlive && player.Id != mafia.Id))
        {
            GameEngine.CastVote(game, voter.Id, mafia.Id);
        }

        var result = GameEngine.ResolveVoting(game, Now.AddHours(1));

        Assert.True(result.GameEnded);
        Assert.Equal(GameTeam.Citizens, result.WinnerTeam);
        Assert.Equal(GamePhase.Ended, game.Phase);
        Assert.True(citizen.IsWinner);
        Assert.False(mafia.IsWinner);
        Assert.Equal(Now.AddHours(1), game.EndedAtUtc);
    }

    [Fact]
    public void MafiaWinsWhenTheirAliveCountReachesCitizensCount()
    {
        var game = CreateStartedGame(6);
        var mafia = PlayerWithRole(game, GameRole.Mafia);
        var doctor = PlayerWithRole(game, GameRole.Doctor);
        var detective = PlayerWithRole(game, GameRole.Detective);

        while (game.Phase != GamePhase.Ended)
        {
            var victim = game.Players.FirstOrDefault(player => player.IsAlive && player.Role == GameRole.Citizen)
                ?? game.Players.First(player => player.IsAlive && player.Team == GameTeam.Citizens &&
                    player.Role != GameRole.Doctor);
            GameEngine.SubmitNightAction(game, mafia.Id, victim.Id);
            GameEngine.SubmitNightAction(game, doctor.Id, doctor.Id, preventConsecutiveDoctorProtection: false);
            GameEngine.SubmitNightAction(game, detective.Id, mafia.Id);
            var nightResult = GameEngine.ResolveNight(game);

            if (nightResult.GameEnded)
            {
                break;
            }

            GameEngine.StartDayDiscussion(game);
            GameEngine.StartVoting(game);
            GameEngine.ResolveVoting(game);
        }

        Assert.Equal(GameTeam.Mafia, game.WinnerTeam);
        Assert.True(mafia.IsWinner);
        Assert.Equal(GamePhase.Ended, game.Phase);
    }

    [Fact]
    public void LeaveLobby_TransfersHostToTheEarliestRemainingPlayer()
    {
        var game = CreateLobby(3);

        GameEngine.LeaveLobby(game, "host");

        Assert.Equal("player-1", game.HostUserId);
        Assert.DoesNotContain(game.Players, player => player.UserId == "host");
    }

    [Fact]
    public void ExpireDisconnectedLobbyPlayer_RemovesPlayerAndTransfersHost()
    {
        var game = CreateLobby(3);

        GameEngine.ExpireDisconnectedPlayer(game, "host", Now.AddMinutes(1));

        Assert.DoesNotContain(game.Players, player => player.UserId == "host");
        Assert.Equal("player-1", game.HostUserId);
    }

    [Fact]
    public void ExpireDisconnectedGameHost_EliminatesHostAndTransfersHost()
    {
        var game = CreateStartedGame(8);
        var departingHost = game.Players.Single(player => player.UserId == "host");

        GameEngine.ExpireDisconnectedPlayer(game, "host", Now.AddMinutes(1));

        Assert.False(departingHost.IsAlive);
        Assert.NotEqual("host", game.HostUserId);
        Assert.Contains(game.Players, player => player.UserId == game.HostUserId && player.IsAlive);
    }

    private static GameState CreateStartedGame(int playerCount, GameRoleDistribution? distribution = null)
    {
        var game = CreateLobby(playerCount);
        GameEngine.StartGame(game, "host", distribution, new Random(42), Now);
        return game;
    }

    private static GameState CreateLobby(int playerCount)
    {
        var game = GameEngine.CreateGame("R00M1", "host", Math.Max(GameEngine.MinimumPlayers, playerCount), Now);
        for (var index = 1; index < playerCount; index++)
        {
            GameEngine.JoinGame(game, $"player-{index}", Now.AddSeconds(index));
        }

        return game;
    }

    private static GamePlayer PlayerWithRole(GameState game, GameRole role) =>
        game.Players.First(player => player.Role == role);

    private static void SubmitNightActions(GameState game, Guid mafiaTargetId, Guid doctorTargetId)
    {
        foreach (var mafia in game.Players.Where(player => player.IsAlive && player.Role == GameRole.Mafia))
        {
            GameEngine.SubmitNightAction(game, mafia.Id, mafiaTargetId);
        }

        var doctor = game.Players.SingleOrDefault(player => player.IsAlive && player.Role == GameRole.Doctor);
        if (doctor is not null)
        {
            GameEngine.SubmitNightAction(game, doctor.Id, doctorTargetId);
        }

        var detective = game.Players.SingleOrDefault(player => player.IsAlive && player.Role == GameRole.Detective);
        if (detective is not null)
        {
            var target = game.Players.First(player => player.IsAlive && player.Id != detective.Id && player.Role == GameRole.Mafia);
            GameEngine.SubmitNightAction(game, detective.Id, target.Id);
        }
    }

    private static void BeginVotingWithoutElimination(GameState game)
    {
        var victim = game.Players.First(player => player.IsAlive && player.Role == GameRole.Citizen);
        SubmitNightActions(game, victim.Id, victim.Id);
        GameEngine.ResolveNight(game);
        GameEngine.StartDayDiscussion(game);
        GameEngine.StartVoting(game);
    }

    private static DateTime Now => new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
}
