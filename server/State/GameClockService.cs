using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Server.Hubs;

namespace Server.State;

public class GameClockService : BackgroundService
{
    private readonly GameRoomRepository _repository;
    private readonly IHubContext<GameHub> _hubContext;
    private readonly ILogger<GameClockService> _logger;

    public GameClockService(
        GameRoomRepository repository,
        IHubContext<GameHub> hubContext,
        ILogger<GameClockService> logger)
    {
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
                foreach (var room in _repository.GetAllRooms())
                {
                    if (!room.IsActive || room.IsFinished) continue;

                    await room.Lock.WaitAsync(stoppingToken);
                    try
                    {
                        bool wasFinished = room.IsFinished;

                        room.UpdateClocks();

                        if (room.IsFinished && !wasFinished)
                        {
                            await _hubContext.Clients.Group(room.RoomId).SendAsync("GameEnded", new
                            {
                                room.Winner,
                                room.TerminationReason
                            }, stoppingToken);

                            _ = _repository.ArchiveMatchAsync(room);
                        }
                    }
                    finally
                    {
                        room.Lock.Release();
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error executing periodic GameClock tick.");
            }

            // Tick once every second
            await Task.Delay(1000, stoppingToken);
        }
    }
}