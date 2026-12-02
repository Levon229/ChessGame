using System.Text;
using ChessGame.Logic.Models;

namespace ChessGame.Logic.Notation;

/// <summary>Forsyth–Edwards Notation: reads and writes a position as text.</summary>
public static class Fen
{
    /// <exception cref="FormatException">The FEN is not valid.</exception>
    public static GameState Parse(string fen)
    {
        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4) throw new FormatException("FEN must have at least 4 fields.");

        var state = new GameState();
        ParseBoard(parts[0], state.Board);

        state.SideToMove = parts[1] switch
        {
            "w" => PieceColor.White,
            "b" => PieceColor.Black,
            _ => throw new FormatException("Side to move must be 'w' or 'b'.")
        };

        foreach (char c in parts[2])
        {
            state.Castling |= c switch
            {
                'K' => CastlingRights.WhiteKingside,
                'Q' => CastlingRights.WhiteQueenside,
                'k' => CastlingRights.BlackKingside,
                'q' => CastlingRights.BlackQueenside,
                '-' => CastlingRights.None,
                _ => throw new FormatException("Bad castling field.")
            };
        }

        if (parts[3] != "-")
        {
            if (!Coordinate.TryParse(parts[3], out var ep)) throw new FormatException("Bad en passant field.");
            state.EnPassant = ep;
        }

        state.HalfmoveClock = parts.Length > 4 && int.TryParse(parts[4], out int half) ? half : 0;
        state.FullmoveNumber = parts.Length > 5 && int.TryParse(parts[5], out int full) ? Math.Max(1, full) : 1;
        return state;
    }

    public static string Write(GameState state) =>
        $"{PositionKey(state)} {state.HalfmoveClock} {state.FullmoveNumber}";

    /// <summary>FEN without the move counters: two positions are "the same" for repetition when their keys match.</summary>
    public static string PositionKey(GameState state)
    {
        var sb = new StringBuilder(80);
        for (int r = 0; r < 8; r++)
        {
            int empty = 0;
            for (int c = 0; c < 8; c++)
            {
                if (state.Board[r, c] is { } piece)
                {
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    sb.Append(piece.FenChar);
                }
                else empty++;
            }
            if (empty > 0) sb.Append(empty);
            if (r < 7) sb.Append('/');
        }

        sb.Append(state.SideToMove == PieceColor.White ? " w " : " b ");
        var castling = state.Castling;
        if (castling == CastlingRights.None) sb.Append('-');
        if (castling.HasFlag(CastlingRights.WhiteKingside)) sb.Append('K');
        if (castling.HasFlag(CastlingRights.WhiteQueenside)) sb.Append('Q');
        if (castling.HasFlag(CastlingRights.BlackKingside)) sb.Append('k');
        if (castling.HasFlag(CastlingRights.BlackQueenside)) sb.Append('q');
        sb.Append(' ').Append(state.EnPassant?.ToChessNotation() ?? "-");
        return sb.ToString();
    }

    private static void ParseBoard(string field, Board board)
    {
        var ranks = field.Split('/');
        if (ranks.Length != 8) throw new FormatException("FEN board must have 8 ranks.");

        for (int r = 0; r < 8; r++)
        {
            int c = 0;
            foreach (char ch in ranks[r])
            {
                if (char.IsDigit(ch)) { c += ch - '0'; continue; }
                if (c > 7) throw new FormatException("FEN rank too long.");
                board[r, c++] = Piece.FromFenChar(ch) ?? throw new FormatException($"Bad FEN piece '{ch}'.");
            }
            if (c != 8) throw new FormatException("FEN rank must have 8 squares.");
        }

        if (board.FindKing(PieceColor.White) is null || board.FindKing(PieceColor.Black) is null)
            throw new FormatException("Both kings must be on the board.");
    }
}
