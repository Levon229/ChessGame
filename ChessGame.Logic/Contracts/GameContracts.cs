namespace ChessGame.Logic.Contracts;

public enum GamePhase { Waiting, Playing, Finished }

public sealed record PlayerInfo(string Name, bool Connected);

/// <summary>Everything a client needs to render a game. Sent by the server after every change.</summary>
public sealed record GameSnapshot(
    string Code,
    string Fen,
    IReadOnlyList<string> SanMoves,
    string? LastMoveUci,
    PlayerInfo? White,
    PlayerInfo? Black,
    GamePhase Phase,
    string? Result,          // "1-0", "0-1", "½-½"
    string? EndReason,       // human-readable reason
    long WhiteMs,
    long BlackMs,
    bool ClockRunning,
    int InitialMinutes,
    int IncrementSeconds,
    bool? DrawOfferedByWhite,
    bool? RematchOfferedByWhite,
    int Spectators);

/// <summary>Color: "w", "b" or null for a spectator.</summary>
public sealed record JoinResult(bool Ok, string? Error, string? Color, GameSnapshot? Snapshot);

public sealed record OpenGame(string Code, string HostName, int InitialMinutes, int IncrementSeconds, string HostColor);

/// <summary>Server → client calls (strongly typed SignalR hub).</summary>
public interface IChessClient
{
    Task GameUpdated(GameSnapshot snapshot);
    Task LobbyChanged();
}
