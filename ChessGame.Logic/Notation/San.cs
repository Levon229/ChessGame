using System.Text;
using ChessGame.Logic.Models;

namespace ChessGame.Logic.Notation;

/// <summary>Standard Algebraic Notation ("Nf3", "exd6", "O-O", "a8=Q").</summary>
public static class San
{
    /// <summary>Formats a legal move in the position before it is played. Check/mate suffixes are added by the caller.</summary>
    public static string Format(GameState state, Move move)
    {
        if (move.Flag == MoveFlag.CastleKingside) return "O-O";
        if (move.Flag == MoveFlag.CastleQueenside) return "O-O-O";

        var piece = state.Board[move.From]!;
        bool capture = state.Board[move.To] is not null || move.Flag == MoveFlag.EnPassant;
        var sb = new StringBuilder();

        if (piece.Type == PieceType.Pawn)
        {
            if (capture) sb.Append(File(move.From)).Append('x');
            sb.Append(move.To.ToChessNotation());
            if (move.Promotion is { } p) sb.Append('=').Append(Piece.Get(p, PieceColor.White).SanLetter);
            return sb.ToString();
        }

        sb.Append(piece.SanLetter).Append(Disambiguation(state, move, piece.Type));
        if (capture) sb.Append('x');
        sb.Append(move.To.ToChessNotation());
        return sb.ToString();
    }

    /// <summary>"Rad1" vs "Rhd1": adds file, rank or both when another piece of the same type can reach the square.</summary>
    private static string Disambiguation(GameState state, Move move, PieceType type)
    {
        var rivals = state.GetLegalMoves()
            .Where(o => o.To == move.To && o.From != move.From && state.Board[o.From]!.Type == type)
            .ToList();

        if (rivals.Count == 0) return "";
        if (rivals.All(o => o.From.Col != move.From.Col)) return File(move.From).ToString();
        if (rivals.All(o => o.From.Row != move.From.Row)) return (8 - move.From.Row).ToString();
        return move.From.ToChessNotation();
    }

    private static char File(Coordinate c) => (char)('a' + c.Col);
}
