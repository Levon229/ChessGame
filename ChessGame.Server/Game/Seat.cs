namespace ChessGame.Server.Game;

/// <summary>A player's place in a room. Identity is the secret <see cref="PlayerId"/>, not the connection.</summary>
public sealed class Seat(string playerId, string name)
{
    public string PlayerId { get; } = playerId;
    public string Name { get; } = name;
    public string? ConnectionId { get; private set; }
    public DateTimeOffset? DisconnectedAt { get; private set; }
    public bool Connected => ConnectionId is not null;

    public void Connect(string connectionId)
    {
        ConnectionId = connectionId;
        DisconnectedAt = null;
    }

    public void Disconnect(DateTimeOffset now)
    {
        ConnectionId = null;
        DisconnectedAt = now;
    }

    public bool AbandonedAt(DateTimeOffset now, TimeSpan grace) =>
        !Connected && DisconnectedAt is { } at && now - at > grace;
}

public readonly record struct TimeControl(int Minutes, int IncrementSeconds)
{
    public bool IsTimed => Minutes > 0;
    public long InitialMs => Minutes * 60_000L;
    public long IncrementMs => IncrementSeconds * 1000L;
}
