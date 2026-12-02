using System.Text.RegularExpressions;
using ChessGame.Logic.Contracts;
using ChessGame.Server.Game;
using Microsoft.AspNetCore.SignalR;

namespace ChessGame.Server.Hubs;

/// <summary>
/// Real-time API. The server is authoritative: every move is re-validated by ChessGame.Logic,
/// clocks are measured here, and players are identified by a secret per-browser token.
/// </summary>
public sealed partial class GameHub(GameManager games) : Hub<IChessClient>
{
    [GeneratedRegex("^[A-Z2-9]{6}$")] private static partial Regex CodeRegex();
    [GeneratedRegex("^[a-h][1-8][a-h][1-8][qrbn]?$")] private static partial Regex UciRegex();

    private static readonly int[] AllowedMinutes = [0, 1, 3, 5, 10, 15, 30, 60];

    public async Task<JoinResult> CreateGame(string playerId, string name, int minutes, int increment, string color, bool isPublic)
    {
        if (!Guid.TryParse(playerId, out _)) return Fail("Սխալ նույնացուցիչ։");
        if (!AllowedMinutes.Contains(minutes)) return Fail("Անթույլատրելի ժամանակ։");
        if (increment is < 0 or > 30 || (minutes == 0 && increment != 0)) return Fail("Անթույլատրելի հավելում։");

        bool white = color switch { "w" => true, "b" => false, _ => Random.Shared.Next(2) == 0 };

        var room = games.Create(minutes, increment, isPublic);
        JoinResult result;
        lock (room)
        {
            var seat = new Seat(playerId, CleanName(name)) { ConnectionId = Context.ConnectionId };
            if (white) room.White = seat; else room.Black = seat;
            result = new JoinResult(true, null, white ? "w" : "b", room.ToSnapshot(games.Now));
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
        if (isPublic) await Clients.All.LobbyChanged();
        return result;
    }

    /// <summary>Join as a player (free seat), reconnect (same token) or watch (game full).</summary>
    public async Task<JoinResult> JoinGame(string code, string playerId, string name)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (!CodeRegex().IsMatch(code)) return Fail("Խաղի կոդը պետք է լինի 6 նիշ։");
        if (!Guid.TryParse(playerId, out _)) return Fail("Սխալ նույնացուցիչ։");
        if (games.Find(code) is not { } room) return Fail("Այդպիսի խաղ չկա կամ արդեն փակվել է։");

        string? color;
        bool lobbyChanged = false;
        GameSnapshot snapshot;
        lock (room)
        {
            var now = games.Now;
            Seat? seat = room.White?.PlayerId == playerId ? room.White
                       : room.Black?.PlayerId == playerId ? room.Black : null;

            if (seat is null && room.Phase == GamePhase.Waiting)
            {
                seat = new Seat(playerId, CleanName(name));
                if (room.White is null) room.White = seat; else room.Black = seat;
                room.Phase = GamePhase.Playing;
                room.TurnStartedAt = now;
                lobbyChanged = room.IsPublic;
            }

            if (seat is not null)
            {
                seat.ConnectionId = Context.ConnectionId;
                seat.DisconnectedAt = null;
                room.Spectators.Remove(Context.ConnectionId);
                color = room.IsWhite(seat) ? "w" : "b";
            }
            else
            {
                room.Spectators.Add(Context.ConnectionId);
                color = null;
            }

            room.LastActivity = now;
            snapshot = room.ToSnapshot(now);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
        await Clients.OthersInGroup(room.Code).GameUpdated(snapshot);
        if (lobbyChanged) await Clients.All.LobbyChanged();
        return new JoinResult(true, null, color, snapshot);
    }

    public Task<string?> MakeMove(string code, string uci)
    {
        if (uci is null || !UciRegex().IsMatch(uci)) return Task.FromResult<string?>("Քայլի սխալ ձևաչափ։");
        return Act(code, (room, seat) => games.Move(room, seat, uci));
    }

    public Task<string?> Resign(string code) => Act(code, (room, seat) =>
    {
        if (room.Phase != GamePhase.Playing) return "Խաղը չի ընթանում։";
        room.StopClock(games.Now);
        room.Finish(!room.IsWhite(seat), $"{seat.Name}-ը հանձնվեց");
        return null;
    });

    /// <summary>Offers a draw, or accepts the opponent's pending offer.</summary>
    public Task<string?> OfferDraw(string code) => Act(code, (room, seat) =>
    {
        if (room.Phase != GamePhase.Playing) return "Խաղը չի ընթանում։";
        bool white = room.IsWhite(seat);
        if (room.DrawOfferedByWhite == !white)
        {
            room.StopClock(games.Now);
            room.Finish(null, "Համաձայնեցված ոչ-ոքի");
        }
        else
        {
            room.DrawOfferedByWhite = white;
        }
        return null;
    });

    public Task<string?> DeclineDraw(string code) => Act(code, (room, seat) =>
    {
        if (room.DrawOfferedByWhite == !room.IsWhite(seat)) room.DrawOfferedByWhite = null;
        return null;
    });

    /// <summary>Both players ask → the same room restarts with colors swapped.</summary>
    public Task<string?> Rematch(string code) => Act(code, (room, seat) =>
    {
        if (room.Phase != GamePhase.Finished) return "Խաղը դեռ չի ավարտվել։";
        if (room.White is null || room.Black is null) return "Հակառակորդ չկա։";
        bool white = room.IsWhite(seat);
        if (room.RematchOfferedByWhite == !white)
        {
            (room.White, room.Black) = (room.Black, room.White);
            room.Reset();
            room.TurnStartedAt = games.Now;
        }
        else
        {
            room.RematchOfferedByWhite = white;
        }
        return null;
    });

    public Task<List<OpenGame>> GetOpenGames() => Task.FromResult(games.OpenGames());

    public async Task LeaveGame(string code)
    {
        if (games.Find(code) is { } room)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, room.Code);
            await Detach(room);
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        foreach (var room in games.RoomsOf(Context.ConnectionId).ToList())
            await Detach(room);
        await base.OnDisconnectedAsync(exception);
    }

    // ---------------- helpers ----------------

    /// <summary>Runs a player action under the room lock and broadcasts the new state on success.</summary>
    private async Task<string?> Act(string code, Func<GameRoom, Seat, string?> action)
    {
        if (games.Find(code) is not { } room) return "Խաղը չի գտնվել։";

        GameSnapshot snapshot;
        lock (room)
        {
            if (room.SeatOf(Context.ConnectionId) is not { } seat) return "Դու այս խաղում խաղացող չես։";
            string? error = action(room, seat);
            if (error is not null) return error;
            room.LastActivity = games.Now;
            snapshot = room.ToSnapshot(games.Now);
        }

        await Clients.Group(room.Code).GameUpdated(snapshot);
        return null;
    }

    private async Task Detach(GameRoom room)
    {
        GameSnapshot snapshot;
        bool lobbyChanged;
        lock (room)
        {
            room.Spectators.Remove(Context.ConnectionId);
            if (room.SeatOf(Context.ConnectionId) is { } seat)
            {
                seat.ConnectionId = null;
                seat.DisconnectedAt = games.Now;
            }
            lobbyChanged = room.IsPublic && room.Phase == GamePhase.Waiting;
            snapshot = room.ToSnapshot(games.Now);
        }
        await Clients.Group(room.Code).GameUpdated(snapshot);
        if (lobbyChanged) await Clients.All.LobbyChanged();
    }

    private static string CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > 20) clean = clean[..20];
        return clean.Length == 0 ? "Անանուն" : clean;
    }

    private static JoinResult Fail(string error) => new(false, error, null, null);
}
