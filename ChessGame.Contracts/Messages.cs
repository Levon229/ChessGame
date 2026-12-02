namespace ChessGame.Contracts;

public sealed record PlayerInfo(string Name, bool Connected);

/// <summary>Everything a client needs to render a game. Sent by the server after every change.</summary>
public sealed record GameSnapshot(
    string Code,
    string Fen,
    IReadOnlyList<string> SanMoves,
    string? LastMoveUci,
    PlayerColor SideToMove,
    PlayerInfo? White,
    PlayerInfo? Black,
    GamePhase Phase,
    GameResult? Result,
    EndReason? EndReason,
    long WhiteMs,
    long BlackMs,
    bool ClockRunning,
    int InitialMinutes,
    int IncrementSeconds,
    PlayerColor? DrawOfferedBy,
    PlayerColor? RematchOfferedBy,
    int Spectators);

public sealed record CreateGameRequest(
    string PlayerId,
    string Name,
    int Minutes,
    int IncrementSeconds,
    PlayerColor? Color,   // null = random
    bool IsPublic);

/// <summary><see cref="Color"/> is null for a spectator.</summary>
public sealed record JoinResult(GameError? Error, PlayerColor? Color, GameSnapshot? Snapshot)
{
    public bool Ok => Error is null;

    public static JoinResult Fail(GameError error) => new(error, null, null);
}

public sealed record OpenGame(string Code, string HostName, int InitialMinutes, int IncrementSeconds, PlayerColor HostColor);

/// <summary>Server → client calls (strongly typed SignalR hub).</summary>
public interface IChessClient
{
    Task GameUpdated(GameSnapshot snapshot);
    Task LobbyChanged();
}
