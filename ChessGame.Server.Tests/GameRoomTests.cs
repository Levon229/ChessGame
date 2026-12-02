using ChessGame.Contracts;
using ChessGame.Logic.Models;
using ChessGame.Server.Game;

namespace ChessGame.Server.Tests;

public class GameRoomTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private const string WhiteConn = "conn-w", BlackConn = "conn-b";
    private static readonly string WhiteId = Guid.NewGuid().ToString(), BlackId = Guid.NewGuid().ToString();

    /// <summary>A started game: white created it, black joined.</summary>
    private static GameRoom NewGame(int minutes = 0, int increment = 0)
    {
        var room = new GameRoom("ABCDEF", new TimeControl(minutes, increment), isPublic: true, T0);
        room.TakeSeat(WhiteId, "White", WhiteConn, PieceColor.White, T0);
        room.Join(BlackId, "Black", BlackConn, T0);
        return room;
    }

    private static void Play(GameRoom room, DateTimeOffset at, params string[] moves)
    {
        for (int i = 0; i < moves.Length; i++)
            Assert.Null(room.Move(i % 2 == 0 ? WhiteConn : BlackConn, moves[i], at));
    }

    [Fact]
    public void Second_player_starts_the_game_and_third_is_spectator()
    {
        var room = NewGame();
        Assert.Equal(GamePhase.Playing, room.ToSnapshot(T0).Phase);
        Assert.Null(room.Join(Guid.NewGuid().ToString(), "Viewer", "conn-x", T0));
        Assert.Equal(1, room.ToSnapshot(T0).Spectators);
    }

    [Fact]
    public void Same_player_id_reconnects_to_the_same_seat()
    {
        var room = NewGame();
        room.Leave(BlackConn, T0);
        Assert.Equal(PieceColor.Black, room.Join(BlackId, "Black", "new-conn", T0));
        Assert.Null(room.Move(WhiteConn, "e2e4", T0));
        Assert.Null(room.Move("new-conn", "e7e5", T0));
    }

    [Fact]
    public void Rejects_moves_out_of_turn_and_from_strangers()
    {
        var room = NewGame();
        Assert.Equal(GameError.NotYourTurn, room.Move(BlackConn, "e7e5", T0));
        Assert.Equal(GameError.NotAPlayer, room.Move("stranger", "e2e4", T0));
        Assert.Equal(GameError.IllegalPieceMove, room.Move(WhiteConn, "e2e5", T0));
    }

    [Fact]
    public void Checkmate_finishes_the_game()
    {
        var room = NewGame();
        Play(room, T0, "f2f3", "e7e5", "g2g4", "d8h4");
        var s = room.ToSnapshot(T0);
        Assert.Equal(GameResult.BlackWins, s.Result);
        Assert.Equal(EndReason.Checkmate, s.EndReason);
    }

    [Fact]
    public void Clock_runs_after_first_moves_and_adds_increment()
    {
        var room = NewGame(minutes: 1, increment: 2);
        Play(room, T0, "e2e4", "e7e5");             // first moves are free
        Assert.Null(room.Move(WhiteConn, "g1f3", T0.AddSeconds(10)));

        var s = room.ToSnapshot(T0.AddSeconds(10));
        Assert.Equal(52_000, s.WhiteMs);              // 60 - 10 + 2
        Assert.Equal(60_000, s.BlackMs);
    }

    [Fact]
    public void Flag_fall_loses_on_time()
    {
        var room = NewGame(minutes: 1);
        Play(room, T0, "e2e4", "e7e5");
        Assert.True(room.CheckTimeouts(T0.AddSeconds(61)));
        var s = room.ToSnapshot(T0.AddSeconds(61));
        Assert.Equal(GameResult.BlackWins, s.Result);
        Assert.Equal(EndReason.Timeout, s.EndReason);
    }

    [Fact]
    public void Disconnected_player_loses_after_grace_period()
    {
        var room = NewGame();
        room.Leave(WhiteConn, T0);
        Assert.False(room.CheckTimeouts(T0.AddSeconds(30)));
        Assert.True(room.CheckTimeouts(T0 + GameRoom.ReconnectGrace + TimeSpan.FromSeconds(1)));
        Assert.Equal(EndReason.Abandonment, room.ToSnapshot(T0).EndReason);
    }

    [Fact]
    public void Draw_needs_both_players_and_a_move_declines_it()
    {
        var room = NewGame();
        Assert.Null(room.OfferDraw(WhiteConn, T0));
        Play(room, T0, "e2e4", "e7e5");               // black moved instead of accepting
        Assert.Null(room.ToSnapshot(T0).DrawOfferedBy);

        Assert.Null(room.OfferDraw(WhiteConn, T0));
        Assert.Null(room.OfferDraw(BlackConn, T0));   // accept
        Assert.Equal(EndReason.DrawAgreement, room.ToSnapshot(T0).EndReason);
    }

    [Fact]
    public void Resign_then_rematch_swaps_colors()
    {
        var room = NewGame();
        Assert.Null(room.Resign(WhiteConn, T0));
        Assert.Equal(GameResult.BlackWins, room.ToSnapshot(T0).Result);

        Assert.Null(room.RequestRematch(WhiteConn, T0));
        Assert.Null(room.RequestRematch(BlackConn, T0));

        var s = room.ToSnapshot(T0);
        Assert.Equal(GamePhase.Playing, s.Phase);
        Assert.Equal("Black", s.White!.Name);
        Assert.Null(room.Move(BlackConn, "e2e4", T0)); // the former black player now moves first
    }
}
