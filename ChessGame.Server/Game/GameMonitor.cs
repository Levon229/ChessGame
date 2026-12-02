using ChessGame.Contracts;
using ChessGame.Server.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace ChessGame.Server.Game;

/// <summary>Background ticker: flag falls, abandoned games and cleanup of stale rooms.</summary>
public sealed class GameMonitor(GameStore store, TimeProvider clock, IHubContext<GameHub, IChessClient> hub, ILogger<GameMonitor> log)
    : BackgroundService
{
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
        var now = clock.GetUtcNow();
        bool lobbyChanged = false;

        foreach (var room in store.All)
        {
            if (room.CheckTimeouts(now))
                await hub.Clients.Group(room.Code).GameUpdated(room.ToSnapshot(now));

            if (room.IsStale(now))
            {
                lobbyChanged |= room.IsOpen;
                store.Remove(room);
            }
        }

        if (lobbyChanged)
            await hub.Clients.All.LobbyChanged();
    }
}
