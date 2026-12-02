using ChessGame.Logic;
using ChessGame.Logic.Models;

namespace ChessGame.Logic.Tests;

public class RulesTests
{
    private static long Perft(GameState s, int depth)
    {
        if (depth == 0) return 1;
        var moves = s.GetLegalMoves();
        if (depth == 1) return moves.Count;
        long n = 0;
        foreach (var m in moves)
        {
            var c = s.Clone(withHistory: false);
            c.MakeMove(m, track: false);
            n += Perft(c, depth - 1);
        }
        return n;
    }

    // Reference numbers from https://www.chessprogramming.org/Perft_Results
    [Theory]
    [InlineData(GameState.StartFen, 4, 197281)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 3, 97862)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 4, 43238)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 3, 9467)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 3, 62379)]
    public void Perft_matches_reference(string fen, int depth, long expected) =>
        Assert.Equal(expected, Perft(GameState.FromFen(fen), depth));

    private static GameState Play(params string[] uci)
    {
        var g = GameState.NewGame();
        foreach (var m in uci)
            Assert.True(g.TryMakeMove(m).Success, m);
        return g;
    }

    [Fact]
    public void Fools_mate_is_checkmate()
    {
        var g = Play("f2f3", "e7e5", "g2g4", "d8h4");
        Assert.Equal(GameStatus.Checkmate, g.Status);
        Assert.Equal(PieceColor.Black, g.Winner);
        Assert.Equal(["f3", "e5", "g4", "Qh4#"], g.SanMoves);
    }

    [Fact]
    public void Stalemate_detected()
    {
        var g = GameState.FromFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1");
        Assert.Equal(GameStatus.Stalemate, g.Status);
    }

    [Fact]
    public void Threefold_repetition_detected()
    {
        var g = Play("g1f3", "g8f6", "f3g1", "f6g8", "g1f3", "g8f6", "f3g1", "f6g8");
        Assert.Equal(GameStatus.ThreefoldRepetition, g.Status);
    }

    [Fact]
    public void En_passant_and_castling_and_promotion()
    {
        var g = Play("e2e4", "a7a6", "e4e5", "d7d5", "e5d6");
        Assert.Equal("exd6", g.SanMoves[^1]);

        var c = GameState.FromFen("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");
        Assert.True(c.TryMakeMove("e1g1").Success);
        Assert.Equal("O-O", c.SanMoves[^1]);

        var p = GameState.FromFen("8/P7/8/8/8/8/8/k6K w - - 0 1");
        Assert.False(p.TryMakeMove("a7a8").Success); // must choose a piece
        Assert.True(p.TryMakeMove("a7a8n").Success);
        Assert.Equal("a8=N", p.SanMoves[^1]);
    }

    [Theory]
    [InlineData("e2e5")]      // pawn can't jump 3
    [InlineData("e1e2")]      // own piece
    [InlineData("e7e5")]      // not your turn
    [InlineData("zz")]        // garbage
    public void Illegal_moves_rejected(string uci) =>
        Assert.False(GameState.NewGame().TryMakeMove(uci).Success);

    [Fact]
    public void Cannot_castle_through_check() =>
        Assert.False(GameState.FromFen("r3k2r/8/8/8/8/5r2/8/R3K2R w KQkq - 0 1").TryMakeMove("e1g1").Success);

    [Fact]
    public void Pinned_piece_cannot_move() =>
        Assert.False(GameState.FromFen("4r1k1/8/8/8/8/8/4B3/4K3 w - - 0 1").TryMakeMove("e2d3").Success);

    [Fact]
    public void Insufficient_material_is_draw() =>
        Assert.Equal(GameStatus.InsufficientMaterial, GameState.FromFen("8/8/4k3/8/8/2B5/8/4K3 w - - 0 1").Status);

    [Fact]
    public void Disambiguation_in_san()
    {
        var g = GameState.FromFen("4k3/8/8/8/8/8/4K3/R6R w - - 0 1");
        g.TryMakeMove("a1d1");
        Assert.Equal("Rad1", g.SanMoves[^1]);
    }

    [Fact]
    public void Fen_roundtrip() =>
        Assert.Equal(GameState.StartFen, GameState.NewGame().ToFen());
}
