using ChessGame.Contracts;
using ChessGame.Logic;
using ChessGame.Logic.Models;

namespace ChessGame.Server.Game;

/// <summary>
/// One online game: players, clocks, offers and result on top of the chess rules in <see cref="GameState"/>.
/// Thread-safe: every public member takes the room's lock. Time is passed in, which keeps it easy to test.
/// </summary>
public sealed class GameRoom
{
    public static readonly TimeSpan ReconnectGrace = TimeSpan.FromSeconds(60);

    private readonly object _sync = new();
    private readonly HashSet<string> _spectators = [];
    private GameState _state = GameState.NewGame();
    private Seat? _white, _black;
    private GamePhase _phase = GamePhase.Waiting;
    private GameResult? _result;
    private EndReason? _endReason;
    private long _whiteMs, _blackMs;
    private DateTimeOffset _turnStartedAt;
    private PieceColor? _drawOfferedBy, _rematchOfferedBy;

    public GameRoom(string code, TimeControl timeControl, bool isPublic, DateTimeOffset now)
    {
        Code = code;
        TimeControl = timeControl;
        IsPublic = isPublic;
        LastActivity = now;
        _whiteMs = _blackMs = timeControl.InitialMs;
    }

    public string Code { get; }
    public TimeControl TimeControl { get; }
    public bool IsPublic { get; }
    public DateTimeOffset LastActivity { get; private set; }

    /// <summary>Listed in the lobby: public, waiting for an opponent, host still here.</summary>
    public bool IsOpen
    {
        get { lock (_sync) return IsPublic && _phase == GamePhase.Waiting && (_white ?? _black)?.Connected == true; }
    }

    // Clocks start once both sides have made their first move, like on most chess sites.
    private bool ClockRunning => TimeControl.IsTimed && _phase == GamePhase.Playing && _state.UciMoves.Count >= 2;

    // ---------------- players ----------------

    /// <summary>Takes the creator's seat. Called once, right after the room is created.</summary>
    public void TakeSeat(string playerId, string name, string connectionId, PieceColor color, DateTimeOffset now)
    {
        lock (_sync)
        {
            var seat = new Seat(playerId, name);
            seat.Connect(connectionId);
            if (color == PieceColor.White) _white = seat; else _black = seat;
            LastActivity = now;
        }
    }

    /// <summary>Reconnects a known player, fills the free seat, or adds a spectator. Returns the caller's color (null = spectator).</summary>
    public PieceColor? Join(string playerId, string name, string connectionId, DateTimeOffset now)
    {
        lock (_sync)
        {
            LastActivity = now;
            var seat = _white?.PlayerId == playerId ? _white : _black?.PlayerId == playerId ? _black : null;

            if (seat is null && _phase == GamePhase.Waiting)
            {
                seat = new Seat(playerId, name);
                if (_white is null) _white = seat; else _black = seat;
                _phase = GamePhase.Playing;
                _turnStartedAt = now;
            }

            if (seat is null)
            {
                _spectators.Add(connectionId);
                return null;
            }

            seat.Connect(connectionId);
            _spectators.Remove(connectionId);
            return ColorOf(seat);
        }
    }

    /// <summary>Marks the connection as gone. Returns false if it wasn't in this room.</summary>
    public bool Leave(string connectionId, DateTimeOffset now)
    {
        lock (_sync)
        {
            bool wasSpectator = _spectators.Remove(connectionId);
            var seat = SeatOf(connectionId);
            seat?.Disconnect(now);
            return wasSpectator || seat is not null;
        }
    }

    public bool Contains(string connectionId)
    {
        lock (_sync) return SeatOf(connectionId) is not null || _spectators.Contains(connectionId);
    }

    // ---------------- player actions ----------------

    public GameError? Move(string connectionId, string uci, DateTimeOffset now) => Act(connectionId, now, color =>
    {
        if (_phase == GamePhase.Waiting) return GameError.WaitingForOpponent;
        if (_phase == GamePhase.Finished) return GameError.GameNotInProgress;
        if (_state.SideToMove != color) return GameError.NotYourTurn;
        if (FlagFell(now)) return GameError.TimeExpired;

        bool clockWasRunning = ClockRunning;
        long remaining = RemainingMs(color, now);

        var result = _state.TryMakeMove(uci);
        if (!result.Success) return result.Error.ToContract();

        if (clockWasRunning) SetClock(color, remaining + TimeControl.IncrementMs);
        _turnStartedAt = now;
        if (_drawOfferedBy != color) _drawOfferedBy = null; // moving declines the opponent's offer

        if (_state.IsGameOver)
            Finish(_state.Winner is { } w ? Mapping.WinFor(w) : GameResult.Draw, _state.Status.ToEndReason());
        return null;
    });

    public GameError? Resign(string connectionId, DateTimeOffset now) => Act(connectionId, now, color =>
    {
        if (_phase != GamePhase.Playing) return GameError.GameNotInProgress;
        StopClock(now);
        Finish(Mapping.WinFor(color.Opposite()), EndReason.Resignation);
        return null;
    });

    /// <summary>Offers a draw, or accepts it if the opponent already offered one.</summary>
    public GameError? OfferDraw(string connectionId, DateTimeOffset now) => Act(connectionId, now, color =>
    {
        if (_phase != GamePhase.Playing) return GameError.GameNotInProgress;
        if (_drawOfferedBy == color.Opposite())
        {
            StopClock(now);
            Finish(GameResult.Draw, EndReason.DrawAgreement);
        }
        else
        {
            _drawOfferedBy = color;
        }
        return null;
    });

    public GameError? DeclineDraw(string connectionId, DateTimeOffset now) => Act(connectionId, now, color =>
    {
        if (_drawOfferedBy == color.Opposite()) _drawOfferedBy = null;
        return null;
    });

    /// <summary>When both players ask, the room restarts with colors swapped.</summary>
    public GameError? RequestRematch(string connectionId, DateTimeOffset now) => Act(connectionId, now, color =>
    {
        if (_phase != GamePhase.Finished) return GameError.GameNotFinished;
        if (_white is null || _black is null) return GameError.WaitingForOpponent;

        if (_rematchOfferedBy == color.Opposite())
            Restart(now);
        else
            _rematchOfferedBy = color;
        return null;
    });

    // ---------------- background checks ----------------

    /// <summary>Ends the game on flag fall or abandonment. Returns true if something changed.</summary>
    public bool CheckTimeouts(DateTimeOffset now)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Playing) return false;
            if (FlagFell(now)) return true;

            foreach (var seat in new[] { _white, _black })
            {
                if (seat is not null && seat.AbandonedAt(now, ReconnectGrace))
                {
                    StopClock(now);
                    Finish(Mapping.WinFor(ColorOf(seat).Opposite()), EndReason.Abandonment);
                    return true;
                }
            }
            return false;
        }
    }

    public bool IsStale(DateTimeOffset now)
    {
        lock (_sync)
        {
            bool empty = _white?.Connected != true && _black?.Connected != true && _spectators.Count == 0;
            var idle = now - LastActivity;
            return _phase switch
            {
                GamePhase.Waiting => empty && idle > TimeSpan.FromMinutes(5),
                GamePhase.Finished => (empty && idle > TimeSpan.FromMinutes(2)) || idle > TimeSpan.FromHours(1),
                _ => idle > TimeSpan.FromHours(6)
            };
        }
    }

    // ---------------- views ----------------

    public OpenGame? ToOpenGame()
    {
        lock (_sync)
        {
            var host = _white ?? _black;
            return IsPublic && _phase == GamePhase.Waiting && host is { Connected: true }
                ? new OpenGame(Code, host.Name, TimeControl.Minutes, TimeControl.IncrementSeconds, ColorOf(host).ToContract())
                : null;
        }
    }

    public GameSnapshot ToSnapshot(DateTimeOffset now)
    {
        lock (_sync)
        {
            return new GameSnapshot(
                Code,
                _state.ToFen(),
                _state.SanMoves.ToArray(),
                _state.UciMoves.Count > 0 ? _state.UciMoves[^1] : null,
                _state.SideToMove.ToContract(),
                _white is null ? null : new PlayerInfo(_white.Name, _white.Connected),
                _black is null ? null : new PlayerInfo(_black.Name, _black.Connected),
                _phase,
                _result,
                _endReason,
                RemainingMs(PieceColor.White, now),
                RemainingMs(PieceColor.Black, now),
                ClockRunning,
                TimeControl.Minutes,
                TimeControl.IncrementSeconds,
                _drawOfferedBy?.ToContract(),
                _rematchOfferedBy?.ToContract(),
                _spectators.Count);
        }
    }

    // ---------------- internals (caller holds the lock) ----------------

    private GameError? Act(string connectionId, DateTimeOffset now, Func<PieceColor, GameError?> action)
    {
        lock (_sync)
        {
            if (SeatOf(connectionId) is not { } seat) return GameError.NotAPlayer;
            var error = action(ColorOf(seat));
            if (error is null) LastActivity = now;
            return error;
        }
    }

    private Seat? SeatOf(string connectionId) =>
        _white?.ConnectionId == connectionId ? _white : _black?.ConnectionId == connectionId ? _black : null;

    private PieceColor ColorOf(Seat seat) => ReferenceEquals(seat, _white) ? PieceColor.White : PieceColor.Black;

    private long RemainingMs(PieceColor color, DateTimeOffset now)
    {
        long ms = color == PieceColor.White ? _whiteMs : _blackMs;
        if (ClockRunning && _state.SideToMove == color)
            ms -= (long)(now - _turnStartedAt).TotalMilliseconds;
        return Math.Max(0, ms);
    }

    private void SetClock(PieceColor color, long ms)
    {
        if (color == PieceColor.White) _whiteMs = ms; else _blackMs = ms;
    }

    private void StopClock(DateTimeOffset now)
    {
        if (ClockRunning) SetClock(_state.SideToMove, RemainingMs(_state.SideToMove, now));
    }

    /// <summary>Ends the game if the side to move is out of time. A flag fall is a draw if the opponent can't mate.</summary>
    private bool FlagFell(DateTimeOffset now)
    {
        if (!ClockRunning) return false;
        var side = _state.SideToMove;
        if (RemainingMs(side, now) > 0) return false;

        StopClock(now);
        if (_state.HasMatingMaterial(side.Opposite()))
            Finish(Mapping.WinFor(side.Opposite()), EndReason.Timeout);
        else
            Finish(GameResult.Draw, EndReason.TimeoutVsInsufficientMaterial);
        return true;
    }

    private void Finish(GameResult result, EndReason reason)
    {
        _phase = GamePhase.Finished;
        _result = result;
        _endReason = reason;
        _drawOfferedBy = null;
    }

    private void Restart(DateTimeOffset now)
    {
        (_white, _black) = (_black, _white);
        _state = GameState.NewGame();
        _phase = GamePhase.Playing;
        _result = null;
        _endReason = null;
        _whiteMs = _blackMs = TimeControl.InitialMs;
        _drawOfferedBy = _rematchOfferedBy = null;
        _turnStartedAt = now;
    }
}
