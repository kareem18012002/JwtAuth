using System.Collections.Concurrent;

namespace JwtAuth.API.Games;

public sealed class GameConnectionTracker
{
    private readonly ConcurrentDictionary<string, string> _userByConnection = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _roomByConnection = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _connectionsByUser = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTime> _disconnectedAtByUser = new(StringComparer.Ordinal);

    public void Connected(string userId, string connectionId)
    {
        _userByConnection[connectionId] = userId;
        _connectionsByUser.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>())[connectionId] = 0;
        _disconnectedAtByUser.TryRemove(userId, out _);
    }

    public void JoinedRoom(string connectionId, string roomCode) => _roomByConnection[connectionId] = roomCode;

    public void LeftRoom(string connectionId) => _roomByConnection.TryRemove(connectionId, out _);

    public string? RoomForConnection(string connectionId) =>
        _roomByConnection.TryGetValue(connectionId, out var roomCode) ? roomCode : null;

    public string? Disconnected(string connectionId)
    {
        _roomByConnection.TryRemove(connectionId, out _);
        if (!_userByConnection.TryRemove(connectionId, out var userId))
        {
            return null;
        }

        if (_connectionsByUser.TryGetValue(userId, out var connections))
        {
            connections.TryRemove(connectionId, out _);
            if (connections.IsEmpty)
            {
                _disconnectedAtByUser[userId] = DateTime.UtcNow;
            }
        }

        return userId;
    }

    public IReadOnlyCollection<string> ConnectionsForUser(string userId) =>
        _connectionsByUser.TryGetValue(userId, out var connections) ? connections.Keys.ToArray() : [];

    public IReadOnlyCollection<string> ConnectionsForUserInRoom(string userId, string roomCode) =>
        ConnectionsForUser(userId).Where(connectionId =>
            _roomByConnection.TryGetValue(connectionId, out var currentRoom) &&
            string.Equals(currentRoom, roomCode, StringComparison.OrdinalIgnoreCase)).ToArray();

    public DateTime? DisconnectedAt(string userId) =>
        _disconnectedAtByUser.TryGetValue(userId, out var time) ? time : null;
}
