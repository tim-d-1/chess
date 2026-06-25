using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Server.State;

public class MatchmakingTicket
{
    public string Username { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string ConnectionId { get; set; } = string.Empty;
    public DateTime EnqueuedAt { get; set; } = DateTime.UtcNow;
}

public class MatchmakingRegistry
{
    private readonly ConcurrentDictionary<string, MatchmakingTicket> _tickets = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string username, int rating, string connectionId)
    {
        var ticket = new MatchmakingTicket
        {
            Username = username,
            Rating = rating,
            ConnectionId = connectionId,
            EnqueuedAt = DateTime.UtcNow
        };
        _tickets[username] = ticket;
    }

    public void Remove(string username)
    {
        _tickets.TryRemove(username, out _);
    }

    public List<MatchmakingTicket> GetTickets()
    {
        return new List<MatchmakingTicket>(_tickets.Values);
    }
}
