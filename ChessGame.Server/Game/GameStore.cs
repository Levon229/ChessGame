using System.Collections.Concurrent;
using System.Security.Cryptography;
using ChessGame.Contracts;

namespace ChessGame.Server.Game;

/// <summary>In-memory storage of rooms. Holds no game rules; those live in <see cref="GameRoom"/>.</summary>
public sealed class GameStore
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O/1/I
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();

    public IEnumerable<GameRoom> All => _rooms.Values;

    public GameRoom Create(TimeControl timeControl, bool isPublic, DateTimeOffset now)
    {
        while (true)
        {
            var room = new GameRoom(RandomNumberGenerator.GetString(CodeAlphabet, 6), timeControl, isPublic, now);
            if (_rooms.TryAdd(room.Code, room)) return room;
        }
    }

    public GameRoom? Find(string code) => _rooms.GetValueOrDefault(code.Trim().ToUpperInvariant());

    public void Remove(GameRoom room) => _rooms.TryRemove(room.Code, out _);

    public IEnumerable<GameRoom> WithConnection(string connectionId) => _rooms.Values.Where(r => r.Contains(connectionId));

    public List<OpenGame> OpenGames() => _rooms.Values.Select(r => r.ToOpenGame()).OfType<OpenGame>().ToList();
}
