namespace ChessGame.Logic.Models;

public sealed class Board
{
    private readonly Piece?[] _squares = new Piece?[64];

    public Piece? this[Coordinate c]
    {
        get => _squares[c.Row * 8 + c.Col];
        set => _squares[c.Row * 8 + c.Col] = value;
    }

    public Piece? this[int row, int col]
    {
        get => _squares[row * 8 + col];
        set => _squares[row * 8 + col] = value;
    }

    public Board Clone()
    {
        var copy = new Board();
        Array.Copy(_squares, copy._squares, 64);
        return copy;
    }

    public IEnumerable<(Coordinate Square, Piece Piece)> Pieces()
    {
        for (int i = 0; i < 64; i++)
            if (_squares[i] is { } p)
                yield return (new Coordinate(i / 8, i % 8), p);
    }

    public Coordinate? FindKing(bool isWhite)
    {
        for (int i = 0; i < 64; i++)
            if (_squares[i] is { Type: PieceType.King } k && k.IsWhite == isWhite)
                return new Coordinate(i / 8, i % 8);
        return null;
    }

    public bool IsKingInCheck(bool isWhiteKing) =>
        FindKing(isWhiteKing) is { } king && IsSquareAttacked(king, !isWhiteKing);

    /// <summary>Is <paramref name="square"/> attacked by any piece of the given color?</summary>
    public bool IsSquareAttacked(Coordinate square, bool byWhite)
    {
        bool Is(Coordinate c, PieceType type) =>
            c.IsOnBoard && this[c] is { } p && p.IsWhite == byWhite && p.Type == type;

        // Pawns: a white pawn attacks upward (row - 1), so it sits one row below the target.
        int pawnRow = byWhite ? 1 : -1;
        if (Is(square.Offset(pawnRow, -1), PieceType.Pawn) || Is(square.Offset(pawnRow, 1), PieceType.Pawn))
            return true;

        foreach (var (dr, dc) in Piece.KnightJumps)
            if (Is(square.Offset(dr, dc), PieceType.Knight))
                return true;

        for (int dr = -1; dr <= 1; dr++)
        {
            for (int dc = -1; dc <= 1; dc++)
            {
                if (dr == 0 && dc == 0) continue;
                if (Is(square.Offset(dr, dc), PieceType.King))
                    return true;

                bool diagonal = dr != 0 && dc != 0;
                var c = square.Offset(dr, dc);
                while (c.IsOnBoard)
                {
                    if (this[c] is { } p)
                    {
                        if (p.IsWhite == byWhite && (p.Type == PieceType.Queen
                            || (diagonal ? p.Type == PieceType.Bishop : p.Type == PieceType.Rook)))
                            return true;
                        break;
                    }
                    c = c.Offset(dr, dc);
                }
            }
        }
        return false;
    }
}
