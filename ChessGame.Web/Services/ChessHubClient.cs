using ChessGame.Logic.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;

namespace ChessGame.Web.Services;

/// <summary>One SignalR connection per browser tab, shared by all pages.</summary>
public sealed class ChessHubClient(NavigationManager nav, IJSRuntime js) : IAsyncDisposable
{
    private HubConnection? _hub;
    private Task? _starting;

    public string PlayerId { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string? CurrentGame { get; private set; }
    public HubConnectionState State => _hub?.State ?? HubConnectionState.Disconnected;

    public event Action<GameSnapshot>? GameUpdated;
    public event Action? LobbyChanged;
    public event Action? ConnectionChanged;
    /// <summary>Raised after an automatic reconnect re-joined the current game.</summary>
    public event Action<JoinResult>? Rejoined;

    public Task EnsureStartedAsync() => _starting ??= StartAsync();

    private async Task StartAsync()
    {
        PlayerId = await Get("chess.playerId", "sessionStorage") ?? ""; // per tab: survives refresh, two tabs = two players
        if (!Guid.TryParse(PlayerId, out _))
        {
            PlayerId = Guid.NewGuid().ToString();
            await Set("chess.playerId", PlayerId, "sessionStorage");
        }
        Name = await Get("chess.name") ?? "";

        _hub = new HubConnectionBuilder()
            .WithUrl(nav.ToAbsoluteUri("/hub/chess"))
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(30)])
            .Build();

        _hub.On<GameSnapshot>(nameof(IChessClient.GameUpdated), s => GameUpdated?.Invoke(s));
        _hub.On(nameof(IChessClient.LobbyChanged), () => LobbyChanged?.Invoke());

        _hub.Reconnecting += _ => { ConnectionChanged?.Invoke(); return Task.CompletedTask; };
        _hub.Closed += _ => { ConnectionChanged?.Invoke(); return Task.CompletedTask; };
        _hub.Reconnected += async _ =>
        {
            ConnectionChanged?.Invoke();
            if (CurrentGame is { } code)
                Rejoined?.Invoke(await JoinGame(code));
        };

        while (true)
        {
            try
            {
                await _hub.StartAsync();
                ConnectionChanged?.Invoke();
                return;
            }
            catch
            {
                ConnectionChanged?.Invoke();
                await Task.Delay(2000);
            }
        }
    }

    public async Task SetNameAsync(string name)
    {
        Name = name.Trim();
        await Set("chess.name", Name);
    }

    public async Task<JoinResult> CreateGame(int minutes, int increment, string color, bool isPublic)
    {
        var r = await Hub.InvokeAsync<JoinResult>("CreateGame", PlayerId, Name, minutes, increment, color, isPublic);
        if (r.Ok) CurrentGame = r.Snapshot!.Code;
        return r;
    }

    public async Task<JoinResult> JoinGame(string code)
    {
        var r = await Hub.InvokeAsync<JoinResult>("JoinGame", code, PlayerId, Name);
        if (r.Ok) CurrentGame = r.Snapshot!.Code;
        return r;
    }

    public async Task LeaveGame()
    {
        if (CurrentGame is { } code && State == HubConnectionState.Connected)
            await Hub.InvokeAsync("LeaveGame", code);
        CurrentGame = null;
    }

    public Task<string?> MakeMove(string uci) => Call("MakeMove", uci);
    public Task<string?> Resign() => Call("Resign");
    public Task<string?> OfferDraw() => Call("OfferDraw");
    public Task<string?> DeclineDraw() => Call("DeclineDraw");
    public Task<string?> Rematch() => Call("Rematch");
    public Task<List<OpenGame>> GetOpenGames() => Hub.InvokeAsync<List<OpenGame>>("GetOpenGames");

    private async Task<string?> Call(string method, params object?[] extra)
    {
        if (State != HubConnectionState.Connected) return "Կապ չկա սերվերի հետ։";
        try
        {
            return await Hub.InvokeCoreAsync<string?>(method, [CurrentGame, .. extra]);
        }
        catch (Exception ex)
        {
            return "Սերվերի սխալ՝ " + ex.Message;
        }
    }

    private HubConnection Hub => _hub ?? throw new InvalidOperationException("Not connected");

    private async Task<string?> Get(string key, string store = "localStorage")
    {
        try { return await js.InvokeAsync<string?>($"{store}.getItem", key); }
        catch { return null; }
    }

    private async Task Set(string key, string value, string store = "localStorage")
    {
        try { await js.InvokeVoidAsync($"{store}.setItem", key, value); }
        catch { /* private mode: fine, identity just won't survive reload */ }
    }

    public async ValueTask DisposeAsync()
    {
        if (_hub is not null) await _hub.DisposeAsync();
    }
}
