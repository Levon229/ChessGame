using ChessGame.Contracts;
using ChessGame.Logic.Models;
using ChessGame.Server.Game;
using Microsoft.AspNetCore.SignalR;

namespace ChessGame.Server.Hubs;

/// <summary>
/// Thin SignalR adapter: validates input, calls the room and broadcasts the new state.
/// Game rules live in <see cref="GameRoom"/> and ChessGame.Logic.
/// </summary>
public sealed class GameHub(GameStore store, TimeProvider clock) : Hub<IChessClient>
{
    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<JoinResult> CreateGame(CreateGameRequest request)
    {
        var timeControl = new TimeControl(request.Minutes, request.IncrementSeconds);
        if (!InputValidator.IsPlayerId(request.PlayerId) || !InputValidator.IsTimeControl(timeControl))
            return JoinResult.Fail(GameError.InvalidInput);

        var color = request.Color?.ToDomain() ?? (Random.Shared.Next(2) == 0 ? PieceColor.White : PieceColor.Black);
        var room = store.Create(timeControl, request.IsPublic, Now);
        room.TakeSeat(request.PlayerId, InputValidator.CleanName(request.Name), Context.ConnectionId, color, Now);

        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
        if (room.IsOpen) await Clients.All.LobbyChanged();
        return new JoinResult(null, color.ToContract(), room.ToSnapshot(Now));
    }

    /// <summary>Join as a player (free seat), reconnect (same player id) or watch (game full).</summary>
    public async Task<JoinResult> JoinGame(string code, string playerId, string name)
    {
        if (!InputValidator.IsCode(code) || !InputValidator.IsPlayerId(playerId))
            return JoinResult.Fail(GameError.InvalidInput);
        if (store.Find(code) is not { } room)
            return JoinResult.Fail(GameError.GameNotFound);

        bool wasOpen = room.IsOpen;
        var color = room.Join(playerId, InputValidator.CleanName(name), Context.ConnectionId, Now);
        var snapshot = room.ToSnapshot(Now);

        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
        await Clients.OthersInGroup(room.Code).GameUpdated(snapshot);
        if (wasOpen != room.IsOpen) await Clients.All.LobbyChanged();
        return new JoinResult(null, color?.ToContract(), snapshot);
    }

    public Task<GameError?> MakeMove(string code, string uci) =>
        InputValidator.IsUci(uci)
            ? Run(code, room => room.Move(Context.ConnectionId, uci, Now))
            : Task.FromResult<GameError?>(GameError.InvalidInput);

    public Task<GameError?> Resign(string code) => Run(code, room => room.Resign(Context.ConnectionId, Now));
    public Task<GameError?> OfferDraw(string code) => Run(code, room => room.OfferDraw(Context.ConnectionId, Now));
    public Task<GameError?> DeclineDraw(string code) => Run(code, room => room.DeclineDraw(Context.ConnectionId, Now));
    public Task<GameError?> Rematch(string code) => Run(code, room => room.RequestRematch(Context.ConnectionId, Now));

    public List<OpenGame> GetOpenGames() => store.OpenGames();

    public async Task LeaveGame(string code)
    {
        if (InputValidator.IsCode(code) && store.Find(code) is { } room)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, room.Code);
            await Leave(room);
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        foreach (var room in store.WithConnection(Context.ConnectionId).ToList())
            await Leave(room);
        await base.OnDisconnectedAsync(exception);
    }

    private async Task<GameError?> Run(string code, Func<GameRoom, GameError?> action)
    {
        if (!InputValidator.IsCode(code)) return GameError.InvalidInput;
        if (store.Find(code) is not { } room) return GameError.GameNotFound;

        var error = action(room);
        if (error is null)
            await Clients.Group(room.Code).GameUpdated(room.ToSnapshot(Now));
        return error;
    }

    private async Task Leave(GameRoom room)
    {
        bool wasOpen = room.IsOpen;
        if (!room.Leave(Context.ConnectionId, Now)) return;
        await Clients.Group(room.Code).GameUpdated(room.ToSnapshot(Now));
        if (wasOpen != room.IsOpen) await Clients.All.LobbyChanged();
    }
}
