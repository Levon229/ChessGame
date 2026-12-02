namespace ChessGame.Logic.Models;

public enum MoveFlag
{
    None,
    DoublePawnPush,
    EnPassant,
    CastleKingside,
    CastleQueenside
}

public readonly record struct Move(Coordinate From, Coordinate To, PieceType? Promotion = null, MoveFlag Flag = MoveFlag.None)
{
    public bool IsCastle => Flag is MoveFlag.CastleKingside or MoveFlag.CastleQueenside;

    /// <summary>UCI notation, e.g. "e2e4" or "e7e8q".</summary>
    public string ToUci() => From.ToChessNotation() + To.ToChessNotation() + Promotion switch
    {
        PieceType.Queen => "q",
        PieceType.Rook => "r",
        PieceType.Bishop => "b",
        PieceType.Knight => "n",
        _ => ""
    };

    /// <summary>Parses the squares/promotion of a UCI string. Flags are resolved by <see cref="GameState"/>.</summary>
    public static bool TryParseUci(string? uci, out Coordinate from, out Coordinate to, out PieceType? promotion)
    {
        from = to = default;
        promotion = null;
        if (uci is null || (uci.Length != 4 && uci.Length != 5))
            return false;
        if (!Coordinate.TryParse(uci[..2], out from) || !Coordinate.TryParse(uci[2..4], out to))
            return false;
        if (uci.Length == 5)
        {
            promotion = char.ToLowerInvariant(uci[4]) switch
            {
                'q' => PieceType.Queen,
                'r' => PieceType.Rook,
                'b' => PieceType.Bishop,
                'n' => PieceType.Knight,
                _ => null
            };
            if (promotion is null)
                return false;
        }
        return true;
    }
}
