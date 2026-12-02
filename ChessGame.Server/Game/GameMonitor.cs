using ChessGame.Logic.Contracts;
using ChessGame.Server.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace ChessGame.Server.Game;

/// <summary>Background ticker: flag falls, abandoned games and cleanup of stale rooms.</summary>
public sealed class GameMonitor(GameManager games, IHubContext<GameHub, IChessClient> hub, ILogger<GameMonitor> log) : BackgroundService
{
    public static readonly TimeSpan ReconnectGrace = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try { await TickAsync(); }
            catch (Exception ex) { log.LogError(ex, "Game monitor tick failed"); }
        }
    }

    private async Task TickAsync()
    {
        var now = games.Now;
        bool lobbyChanged = false;

        foreach (var room in games.Rooms)
        {
            GameSnapshot? changed = null;
            lock (room)
            {
                if (room.Phase == GamePhase.Playing)
                {
                    bool ended = games.CheckFlag(room, now);
                    foreach (var seat in new[] { room.White, room.Black })
                    {
                        if (!ended && seat is { Connected: false, DisconnectedAt: { } at } && now - at > ReconnectGrace)
                        {
                            room.StopClock(now);
                            room.Finish(!room.IsWhite(seat), $"{seat.Name}-ը լքեց խաղը");
                            ended = true;
                        }
                    }
                    if (ended)
                    {
                        room.LastActivity = now;
                        changed = room.ToSnapshot(now);
                    }
                }

                bool nobodyHere = room.White?.Connected != true && room.Black?.Connected != true && room.Spectators.Count == 0;
                bool stale = room.Phase switch
                {
                    GamePhase.Waiting => nobodyHere && now - room.LastActivity > TimeSpan.FromMinutes(5),
                    GamePhase.Finished => (nobodyHere && now - room.LastActivity > TimeSpan.FromMinutes(2))
                                          || now - room.LastActivity > TimeSpan.FromHours(1),
                    _ => now - room.LastActivity > TimeSpan.FromHours(6)
                };
                if (stale)
                {
                    games.Remove(room);
                    lobbyChanged |= room.IsPublic;
                }
            }

            if (changed is not null)
                await hub.Clients.Group(room.Code).GameUpdated(changed);
        }

        if (lobbyChanged)
            await hub.Clients.All.LobbyChanged();
    }
}
