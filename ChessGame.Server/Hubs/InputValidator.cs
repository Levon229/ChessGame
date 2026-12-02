using System.Text.RegularExpressions;
using ChessGame.Server.Game;

namespace ChessGame.Server.Hubs;

/// <summary>Checks everything that comes from the browser before it reaches the game.</summary>
public static partial class InputValidator
{
    private static readonly int[] AllowedMinutes = [0, 1, 3, 5, 10, 15, 30, 60];

    [GeneratedRegex("^[A-Z2-9]{6}$")] private static partial Regex CodeRegex();
    [GeneratedRegex("^[a-h][1-8][a-h][1-8][qrbn]?$")] private static partial Regex UciRegex();

    public static bool IsCode(string? code) => code is not null && CodeRegex().IsMatch(code.Trim().ToUpperInvariant());
    public static bool IsPlayerId(string? id) => Guid.TryParse(id, out _);
    public static bool IsUci(string? uci) => uci is not null && UciRegex().IsMatch(uci);

    public static bool IsTimeControl(TimeControl tc) =>
        AllowedMinutes.Contains(tc.Minutes) && tc.IncrementSeconds is >= 0 and <= 30 && (tc.IsTimed || tc.IncrementSeconds == 0);

    /// <summary>Trims, drops control characters and limits to 20 chars.</summary>
    public static string CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > 20) clean = clean[..20];
        return clean.Length == 0 ? "Player" : clean;
    }
}
