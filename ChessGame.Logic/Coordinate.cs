namespace ChessGame.Logic;

/// <summary>Board square. Row 0 is rank 8 (black's back rank), Col 0 is file "a".</summary>
public readonly record struct Coordinate(int Row, int Col)
{
    public bool IsOnBoard => Row is >= 0 and < 8 && Col is >= 0 and < 8;

    public static Coordinate FromRowCol(int row, int col) => new(row, col);

    public Coordinate Offset(int dRow, int dCol) => new(Row + dRow, Col + dCol);

    public bool IsLightSquare => (Row + Col) % 2 == 0;

    public string ToChessNotation() => $"{(char)('a' + Col)}{8 - Row}";

    public override string ToString() => ToChessNotation();

    public static bool TryParse(string? input, out Coordinate coordinate)
    {
        coordinate = default;
        if (input is null || input.Length != 2)
            return false;

        char file = char.ToLowerInvariant(input[0]);
        char rank = input[1];
        if (file is < 'a' or > 'h' || rank is < '1' or > '8')
            return false;

        coordinate = new Coordinate(8 - (rank - '0'), file - 'a');
        return true;
    }
}
