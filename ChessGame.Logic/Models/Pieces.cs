namespace ChessGame.Logic.Models;

/// <summary>
/// Base class for all pieces. Pieces are immutable and shared (see <see cref="Piece.Get"/>);
/// each one knows how it moves (pseudo-legal moves). King-safety is checked by <see cref="GameState"/>.
/// </summary>
public abstract class Piece
{
    protected static readonly (int, int)[] Orthogonal = [(1, 0), (-1, 0), (0, 1), (0, -1)];
    protected static readonly (int, int)[] Diagonal = [(1, 1), (1, -1), (-1, 1), (-1, -1)];
    protected static readonly (int, int)[] AllDirections = [.. Orthogonal, .. Diagonal];
    internal static readonly (int, int)[] KnightJumps = [(2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2)];

    protected Piece(bool isWhite) => IsWhite = isWhite;

    public bool IsWhite { get; }
    public abstract PieceType Type { get; }

    public char FenChar
    {
        get
        {
            char c = Type switch
            {
                PieceType.Pawn => 'p',
                PieceType.Knight => 'n',
                PieceType.Bishop => 'b',
                PieceType.Rook => 'r',
                PieceType.Queen => 'q',
                _ => 'k'
            };
            return IsWhite ? char.ToUpperInvariant(c) : c;
        }
    }

    /// <summary>SAN letter ("" for pawns).</summary>
    public string SanLetter => Type == PieceType.Pawn ? "" : char.ToUpperInvariant(FenChar).ToString();

    public abstract IEnumerable<Move> GetPseudoLegalMoves(GameState state, Coordinate from);

    protected IEnumerable<Move> Slide(Board board, Coordinate from, (int, int)[] directions, bool repeat)
    {
        foreach (var (dr, dc) in directions)
        {
            var to = from.Offset(dr, dc);
            while (to.IsOnBoard)
            {
                var target = board[to];
                if (target is null)
                {
                    yield return new Move(from, to);
                }
                else
                {
                    if (target.IsWhite != IsWhite)
                        yield return new Move(from, to);
                    break;
                }
                if (!repeat) break;
                to = to.Offset(dr, dc);
            }
        }
    }

    private static readonly Piece[] Cache =
    [
        new Pawn(true), new Knight(true), new Bishop(true), new Rook(true), new Queen(true), new King(true),
        new Pawn(false), new Knight(false), new Bishop(false), new Rook(false), new Queen(false), new King(false)
    ];

    public static Piece Get(PieceType type, bool isWhite) =>
        Cache.First(p => p.Type == type && p.IsWhite == isWhite);

    public static Piece? FromFenChar(char c) => char.ToLowerInvariant(c) switch
    {
        'p' => Get(PieceType.Pawn, char.IsUpper(c)),
        'n' => Get(PieceType.Knight, char.IsUpper(c)),
        'b' => Get(PieceType.Bishop, char.IsUpper(c)),
        'r' => Get(PieceType.Rook, char.IsUpper(c)),
        'q' => Get(PieceType.Queen, char.IsUpper(c)),
        'k' => Get(PieceType.King, char.IsUpper(c)),
        _ => null
    };
}

public sealed class Knight(bool isWhite) : Piece(isWhite)
{
    public override PieceType Type => PieceType.Knight;
    public override IEnumerable<Move> GetPseudoLegalMoves(GameState s, Coordinate from) => Slide(s.Board, from, KnightJumps, false);
}

public sealed class Bishop(bool isWhite) : Piece(isWhite)
{
    public override PieceType Type => PieceType.Bishop;
    public override IEnumerable<Move> GetPseudoLegalMoves(GameState s, Coordinate from) => Slide(s.Board, from, Diagonal, true);
}

public sealed class Rook(bool isWhite) : Piece(isWhite)
{
    public override PieceType Type => PieceType.Rook;
    public override IEnumerable<Move> GetPseudoLegalMoves(GameState s, Coordinate from) => Slide(s.Board, from, Orthogonal, true);
}

public sealed class Queen(bool isWhite) : Piece(isWhite)
{
    public override PieceType Type => PieceType.Queen;
    public override IEnumerable<Move> GetPseudoLegalMoves(GameState s, Coordinate from) => Slide(s.Board, from, AllDirections, true);
}

public sealed class King(bool isWhite) : Piece(isWhite)
{
    public override PieceType Type => PieceType.King;

    public override IEnumerable<Move> GetPseudoLegalMoves(GameState s, Coordinate from)
    {
        foreach (var m in Slide(s.Board, from, AllDirections, false))
            yield return m;

        // Castling: rights, empty path, king not in / passing through / landing on an attacked square.
        int row = IsWhite ? 7 : 0;
        if (from != new Coordinate(row, 4) || s.Board.IsSquareAttacked(from, !IsWhite))
            yield break;

        var b = s.Board;
        bool rookAt(int col) => b[row, col] is { Type: PieceType.Rook } r && r.IsWhite == IsWhite;

        if (s.Castling.HasFlag(IsWhite ? CastlingRights.WhiteKingside : CastlingRights.BlackKingside)
            && rookAt(7) && b[row, 5] is null && b[row, 6] is null
            && !b.IsSquareAttacked(new(row, 5), !IsWhite) && !b.IsSquareAttacked(new(row, 6), !IsWhite))
            yield return new Move(from, new(row, 6), Flag: MoveFlag.CastleKingside);

        if (s.Castling.HasFlag(IsWhite ? CastlingRights.WhiteQueenside : CastlingRights.BlackQueenside)
            && rookAt(0) && b[row, 1] is null && b[row, 2] is null && b[row, 3] is null
            && !b.IsSquareAttacked(new(row, 3), !IsWhite) && !b.IsSquareAttacked(new(row, 2), !IsWhite))
            yield return new Move(from, new(row, 2), Flag: MoveFlag.CastleQueenside);
    }
}

public sealed class Pawn(bool isWhite) : Piece(isWhite)
{
    private static readonly PieceType[] Promotions = [PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight];

    public override PieceType Type => PieceType.Pawn;

    public override IEnumerable<Move> GetPseudoLegalMoves(GameState s, Coordinate from)
    {
        var b = s.Board;
        int dir = IsWhite ? -1 : 1;
        int startRow = IsWhite ? 6 : 1;
        int lastRow = IsWhite ? 0 : 7;

        var one = from.Offset(dir, 0);
        if (one.IsOnBoard && b[one] is null)
        {
            foreach (var m in WithPromotion(from, one, lastRow)) yield return m;

            var two = from.Offset(2 * dir, 0);
            if (from.Row == startRow && b[two] is null)
                yield return new Move(from, two, Flag: MoveFlag.DoublePawnPush);
        }

        foreach (int dc in (int[])[-1, 1])
        {
            var to = from.Offset(dir, dc);
            if (!to.IsOnBoard) continue;

            if (b[to] is { } target && target.IsWhite != IsWhite)
                foreach (var m in WithPromotion(from, to, lastRow)) yield return m;
            else if (s.EnPassant == to)
                yield return new Move(from, to, Flag: MoveFlag.EnPassant);
        }
    }

    private static IEnumerable<Move> WithPromotion(Coordinate from, Coordinate to, int lastRow)
    {
        if (to.Row != lastRow)
        {
            yield return new Move(from, to);
            yield break;
        }
        foreach (var p in Promotions)
            yield return new Move(from, to, p);
    }
}
