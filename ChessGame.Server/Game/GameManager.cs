using System.Collections.Concurrent;
using System.Security.Cryptography;
using ChessGame.Logic;
using ChessGame.Logic.Contracts;

namespace ChessGame.Server.Game;

/// <summary>In-memory store of all rooms. Chess rules live in ChessGame.Logic; this adds players, clocks and results.</summary>
public sealed class GameManager(TimeProvider time)
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O/1/I
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();

    public DateTimeOffset Now => time.GetUtcNow();
    public IEnumerable<GameRoom> Rooms => _rooms.Values;

    public GameRoom? Find(string? code) =>
        code is not null && _rooms.TryGetValue(code.Trim().ToUpperInvariant(), out var r) ? r : null;

    public GameRoom Create(int minutes, int increment, bool isPublic)
    {
        while (true)
        {
            string code = RandomNumberGenerator.GetString(CodeAlphabet, 6);
            var room = new GameRoom(code, minutes, increment, isPublic, Now);
            if (_rooms.TryAdd(code, room)) return room;
        }
    }

    public void Remove(GameRoom room) => _rooms.TryRemove(room.Code, out _);

    public IEnumerable<GameRoom> RoomsOf(string connectionId) =>
        _rooms.Values.Where(r => { lock (r) return r.SeatOf(connectionId) is not null || r.Spectators.Contains(connectionId); });

    public List<OpenGame> OpenGames()
    {
        var list = new List<OpenGame>();
        foreach (var r in _rooms.Values)
        {
            lock (r)
            {
                var host = r.White ?? r.Black;
                if (r.IsPublic && r.Phase == GamePhase.Waiting && host is { Connected: true })
                    list.Add(new OpenGame(r.Code, host.Name, r.InitialMinutes, r.IncrementSeconds, r.White is not null ? "w" : "b"));
            }
        }
        return list;
    }

    /// <summary>Validated move. Returns an error message or null. Caller holds the room lock.</summary>
    public string? Move(GameRoom room, Seat seat, string uci)
    {
        if (room.Phase == GamePhase.Waiting) return "Սպասում ենք հակառակորդին։";
        if (room.Phase == GamePhase.Finished) return "Խաղն ավարտված է։";

        bool white = room.IsWhite(seat);
        if (room.State.WhiteToMove != white) return "Հիմա քո հերթը չէ։";

        var now = Now;
        if (CheckFlag(room, now)) return "Ժամանակդ սպառվեց։";

        bool clockWasRunning = room.ClockRunning;
        long remaining = room.RemainingMs(white, now);

        var result = room.State.TryMakeMove(uci);
        if (!result.Success) return result.Error;

        if (clockWasRunning)
        {
            long withIncrement = remaining + room.IncrementSeconds * 1000L;
            if (white) room.WhiteMs = withIncrement; else room.BlackMs = withIncrement;
        }
        room.TurnStartedAt = now;
        room.LastActivity = now;
        if (room.DrawOfferedByWhite != white) room.DrawOfferedByWhite = null; // a move declines the opponent's offer

        if (room.State.IsGameOver)
            room.Finish(room.State.WhiteWon, StatusText(room.State.Status));
        return null;
    }

    /// <summary>Ends the game if the side to move ran out of time. Caller holds the lock.</summary>
    public bool CheckFlag(GameRoom room, DateTimeOffset now)
    {
        if (!room.ClockRunning) return false;
        bool white = room.State.WhiteToMove;
        if (room.RemainingMs(white, now) > 0) return false;

        room.StopClock(now);
        bool opponentCanMate = room.State.HasMatingMaterial(!white);
        room.Finish(opponentCanMate ? !white : null,
            opponentCanMate ? "Ժամանակը սպառվեց" : "Ժամանակը սպառվեց, բայց մատի համար նյութ չկա");
        return true;
    }

    private static string StatusText(GameStatus s) => s switch
    {
        GameStatus.Checkmate => "Մատ",
        GameStatus.Stalemate => "Պատ",
        GameStatus.FiftyMoveRule => "50 քայլի կանոն",
        GameStatus.ThreefoldRepetition => "Եռակի կրկնություն",
        GameStatus.InsufficientMaterial => "Մատի համար նյութ չկա",
        _ => ""
    };
}
