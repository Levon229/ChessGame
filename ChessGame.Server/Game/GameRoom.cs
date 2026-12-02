using ChessGame.Logic;
using ChessGame.Logic.Contracts;

namespace ChessGame.Server.Game;

public sealed class Seat(string playerId, string name)
{
    public string PlayerId { get; } = playerId;   // secret token kept in the player's browser, never sent to others
    public string Name { get; set; } = name;
    public string? ConnectionId { get; set; }
    public DateTimeOffset? DisconnectedAt { get; set; }
    public bool Connected => ConnectionId is not null;
}

/// <summary>One game. All access must happen under <c>lock (room)</c>.</summary>
public sealed class GameRoom
{
    public GameRoom(string code, int minutes, int increment, bool isPublic, DateTimeOffset now)
    {
        Code = code;
        InitialMinutes = minutes;
        IncrementSeconds = increment;
        IsPublic = isPublic;
        LastActivity = now;
        Reset();
    }

    public string Code { get; }
    public int InitialMinutes { get; }
    public int IncrementSeconds { get; }
    public bool IsPublic { get; }
    public bool Timed => InitialMinutes > 0;

    public GameState State { get; private set; } = null!;
    public Seat? White { get; set; }
    public Seat? Black { get; set; }
    public HashSet<string> Spectators { get; } = [];

    public GamePhase Phase { get; set; }
    public string? Result { get; private set; }
    public string? EndReason { get; private set; }

    public long WhiteMs { get; set; }
    public long BlackMs { get; set; }
    public DateTimeOffset TurnStartedAt { get; set; }

    public bool? DrawOfferedByWhite { get; set; }
    public bool? RematchOfferedByWhite { get; set; }
    public DateTimeOffset LastActivity { get; set; }

    /// <summary>Clocks start after each side has made its first move (like most chess sites).</summary>
    public bool ClockRunning => Timed && Phase == GamePhase.Playing && State.UciMoves.Count >= 2;

    public void Reset()
    {
        State = GameState.NewGame();
        Phase = White is not null && Black is not null ? GamePhase.Playing : GamePhase.Waiting;
        Result = EndReason = null;
        WhiteMs = BlackMs = InitialMinutes * 60_000L;
        DrawOfferedByWhite = RematchOfferedByWhite = null;
    }

    public Seat? SeatOf(string connectionId) =>
        White?.ConnectionId == connectionId ? White : Black?.ConnectionId == connectionId ? Black : null;

    public bool IsWhite(Seat seat) => ReferenceEquals(seat, White);

    public long RemainingMs(bool white, DateTimeOffset now)
    {
        long ms = white ? WhiteMs : BlackMs;
        if (ClockRunning && State.WhiteToMove == white)
            ms -= (long)(now - TurnStartedAt).TotalMilliseconds;
        return Math.Max(0, ms);
    }

    /// <summary>Freezes the running clock into WhiteMs/BlackMs.</summary>
    public void StopClock(DateTimeOffset now)
    {
        if (!ClockRunning) return;
        if (State.WhiteToMove) WhiteMs = RemainingMs(true, now);
        else BlackMs = RemainingMs(false, now);
    }

    public void Finish(bool? whiteWon, string reason)
    {
        if (Phase == GamePhase.Finished) return;
        Phase = GamePhase.Finished;
        Result = whiteWon switch { true => "1-0", false => "0-1", null => "½-½" };
        EndReason = reason;
        DrawOfferedByWhite = null;
    }

    public GameSnapshot ToSnapshot(DateTimeOffset now) => new(
        Code,
        State.ToFen(),
        State.SanMoves.ToArray(),
        State.UciMoves.Count > 0 ? State.UciMoves[^1] : null,
        White is null ? null : new PlayerInfo(White.Name, White.Connected),
        Black is null ? null : new PlayerInfo(Black.Name, Black.Connected),
        Phase,
        Result,
        EndReason,
        RemainingMs(true, now),
        RemainingMs(false, now),
        ClockRunning,
        InitialMinutes,
        IncrementSeconds,
        DrawOfferedByWhite,
        RematchOfferedByWhite,
        Spectators.Count);
}
