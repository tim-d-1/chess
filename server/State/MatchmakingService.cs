using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Server.Engine;
using Server.Hubs;

namespace Server.State;

public class MatchmakingService : BackgroundService
{
    private readonly MatchmakingRegistry _registry;
    private readonly GameRoomRepository _repository;
    private readonly IHubContext<GameHub> _hubContext;
    private readonly ILogger<MatchmakingService> _logger;

    public MatchmakingService(
        MatchmakingRegistry registry,
        GameRoomRepository repository,
        IHubContext<GameHub> hubContext,
        ILogger<MatchmakingService> logger)
    {
        _registry = registry;
        _repository = repository;
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await MatchmakePassAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during matchmaking execution pass.");
            }
            await Task.Delay(2000, stoppingToken);
        }
    }

    private async Task MatchmakePassAsync()
    {
        var tickets = _registry.GetTickets();
        if (tickets.Count < 2) return;

        var matchedUsernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < tickets.Count; i++)
        {
            var t1 = tickets[i];
            if (matchedUsernames.Contains(t1.Username)) continue;

            for (int j = i + 1; j < tickets.Count; j++)
            {
                var t2 = tickets[j];
                if (matchedUsernames.Contains(t2.Username)) continue;

                // Match players based on rating with window widening over wait time
                double secondsWaiting = (DateTime.UtcNow - t1.EnqueuedAt).TotalSeconds;
                double ratingThreshold = 200.0 + (secondsWaiting * 10.0);

                if (Math.Abs(t1.Rating - t2.Rating) <= ratingThreshold)
                {
                    matchedUsernames.Add(t1.Username);
                    matchedUsernames.Add(t2.Username);

                    _registry.Remove(t1.Username);
                    _registry.Remove(t2.Username);

                    // Create match
                    var room = _repository.CreateRoom(
                        t1.Username,
                        t2.Username,
                        new StandardGameMode(),
                        TimeSpan.FromMinutes(10)
                    );

                    _logger.LogInformation("Matchmaker paired {Player1} ({Rating1}) and {Player2} ({Rating2}) in Room {RoomId}",
                        t1.Username, t1.Rating, t2.Username, t2.Rating, room.RoomId);

                    // Notify clients via SignalR group connections
                    await _hubContext.Clients.Client(t1.ConnectionId).SendAsync("MatchFound", room.RoomId);
                    await _hubContext.Clients.Client(t2.ConnectionId).SendAsync("MatchFound", room.RoomId);
                    break;
                }
            }
        }
    }
}
