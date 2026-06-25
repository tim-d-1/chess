using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Engine;
using Server.State;

namespace Server.Hubs;

public class GameHub : Hub
{
    private readonly GameRoomRepository _repository;
    private readonly MatchmakingRegistry _matchmakingRegistry;
    private readonly IDbContextFactory<ChessDbContext> _dbContextFactory;
    private readonly ILogger<GameHub> _logger;

    public GameHub(
        GameRoomRepository repository,
        MatchmakingRegistry matchmakingRegistry,
        IDbContextFactory<ChessDbContext> dbContextFactory,
        ILogger<GameHub> logger)
    {
        _repository = repository;
        _matchmakingRegistry = matchmakingRegistry;
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    public async Task JoinRoom(string roomId)
    {
        var room = _repository.GetRoom(roomId);
        if (room == null)
        {
            await Clients.Caller.SendAsync("Error", "Game room not found.");
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);

        await Clients.Caller.SendAsync("GameStateUpdate", new
        {
            room.RoomId,
            room.WhitePlayer,
            room.WhiteRating,
            room.BlackPlayer,
            room.BlackRating,
            Board = SerializeBoard(room.BoardState),
            ActiveColor = room.BoardState.ActiveColor.ToString(),
            WhiteTimeMs = room.WhiteTimeRemaining.TotalMilliseconds,
            BlackTimeMs = room.BlackTimeRemaining.TotalMilliseconds,
            room.IsFinished,
            room.Winner,
            room.TerminationReason,
            Moves = room.MoveHistory
        });
    }

    public async Task MakeMove(string roomId, string fromNotation, string toNotation, string? promotionPiece)
    {
        var room = _repository.GetRoom(roomId);
        if (room == null)
        {
            await Clients.Caller.SendAsync("Error", "Game room not found.");
            return;
        }

        string player = Context.User?.Identity?.Name ?? Context.ConnectionId; // fall back to connection ID if unauthenticated

        var httpContext = Context.GetHttpContext();
        if (httpContext != null && httpContext.Request.Query.TryGetValue("username", out var queryUsername))
        {
            player = queryUsername.ToString();
        }

        var from = Position.Parse(fromNotation);
        var to = Position.Parse(toNotation);

        if (from == null || to == null)
        {
            await Clients.Caller.SendAsync("Error", "Invalid position notations. Must be a1-h8.");
            return;
        }

        await room.Lock.WaitAsync();
        try
        {
            // Sync clocks to see if player already timed out
            room.UpdateClocks();

            if (room.IsFinished)
            {
                await Clients.Group(roomId).SendAsync("GameEnded", new
                {
                    room.Winner,
                    room.TerminationReason
                });
                return;
            }

            bool success = room.ProcessMove(player, from, to, promotionPiece, out var error);
            if (!success)
            {
                await Clients.Caller.SendAsync("Error", error ?? "Invalid move.");
                return;
            }

            await Clients.Group(roomId).SendAsync("GameStateUpdate", new
            {
                room.RoomId,
                room.WhitePlayer,
                room.WhiteRating,
                room.BlackPlayer,
                room.BlackRating,
                Board = SerializeBoard(room.BoardState),
                ActiveColor = room.BoardState.ActiveColor.ToString(),
                WhiteTimeMs = room.WhiteTimeRemaining.TotalMilliseconds,
                BlackTimeMs = room.BlackTimeRemaining.TotalMilliseconds,
                room.IsFinished,
                room.Winner,
                room.TerminationReason,
                Moves = room.MoveHistory
            });

            if (room.IsFinished)
            {
                await Clients.Group(roomId).SendAsync("GameEnded", new
                {
                    room.Winner,
                    room.TerminationReason
                });

                _ = _repository.ArchiveMatchAsync(room);
            }
        }
        finally
        {
            room.Lock.Release();
        }
    }

    public async Task Resign(string roomId)
    {
        var room = _repository.GetRoom(roomId);
        if (room == null) return;

        string player = Context.User?.Identity?.Name ?? Context.ConnectionId;
        var httpContext = Context.GetHttpContext();
        if (httpContext != null && httpContext.Request.Query.TryGetValue("username", out var queryUsername))
        {
            player = queryUsername.ToString();
        }

        await room.Lock.WaitAsync();
        try
        {
            room.Resign(player);
            if (room.IsFinished)
            {
                await Clients.Group(roomId).SendAsync("GameEnded", new
                {
                    room.Winner,
                    room.TerminationReason
                });

                _ = _repository.ArchiveMatchAsync(room);
            }
        }
        finally
        {
            room.Lock.Release();
        }
    }

    public Task Ping()
    {
        return Task.CompletedTask;
    }

    public async Task SubmitLatency(string roomId, double rttMs)
    {
        var room = _repository.GetRoom(roomId);
        if (room == null) return;

        string player = Context.User?.Identity?.Name ?? Context.ConnectionId;
        var httpContext = Context.GetHttpContext();
        if (httpContext != null && httpContext.Request.Query.TryGetValue("username", out var queryUsername))
        {
            player = queryUsername.ToString();
        }

        room.AddRttSample(player, rttMs);
        await Task.CompletedTask;
    }

    public async Task JoinQueue(string username)
    {
        int rating = 1500;
        using (var db = _dbContextFactory.CreateDbContext())
        {
            var user = await db.Users.FindAsync(username);
            if (user != null)
            {
                rating = user.Rating;
            }
            else
            {
                user = new User { Username = username, Rating = 1500, PasswordHash = "hashed_pass" };
                db.Users.Add(user);
                await db.SaveChangesAsync();
            }
        }

        _matchmakingRegistry.Add(username, rating, Context.ConnectionId);
        await Clients.Caller.SendAsync("QueueJoined", new { Username = username, Rating = rating });
    }

    public async Task LeaveQueue(string username)
    {
        _matchmakingRegistry.Remove(username);
        await Clients.Caller.SendAsync("QueueLeft", username);
    }

    private object SerializeBoard(BoardState boardState)
    {
        var pieces = new System.Collections.Generic.Dictionary<string, object>();
        foreach (var kvp in boardState.Board)
        {
            pieces[kvp.Key.ToString()] = new
            {
                Color = kvp.Value.Color.ToString(),
                Type = kvp.Value.Type
            };
        }
        return pieces;
    }
}
