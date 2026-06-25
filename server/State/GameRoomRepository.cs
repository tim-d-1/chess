using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Server.Data;
using Server.Engine;

namespace Server.State;

public class GameRoomRepository
{
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly IDbContextFactory<ChessDbContext> _dbContextFactory;
    private readonly BlobServiceClient _blobServiceClient;
    private readonly ILogger<GameRoomRepository> _logger;

    public GameRoomRepository(
        IDbContextFactory<ChessDbContext> dbContextFactory,
        BlobServiceClient blobServiceClient,
        ILogger<GameRoomRepository> logger)
    {
        _dbContextFactory = dbContextFactory;
        _blobServiceClient = blobServiceClient;
        _logger = logger;
    }

    public GameRoom CreateRoom(string whitePlayer, string blackPlayer, IGameMode gameMode, TimeSpan initialTimeLimit)
    {
        string roomId = Guid.NewGuid().ToString("N").Substring(0, 8);

        int whiteRating = 1500;
        int blackRating = 1500;

        using (var db = _dbContextFactory.CreateDbContext())
        {
            var white = db.Users.Find(whitePlayer);
            if (white != null) whiteRating = white.Rating;

            var black = db.Users.Find(blackPlayer);
            if (black != null) blackRating = black.Rating;
        }

        var room = new GameRoom(roomId, whitePlayer, whiteRating, blackPlayer, blackRating, gameMode, initialTimeLimit);
        _rooms[roomId] = room;
        return room;
    }

    public GameRoom? GetRoom(string roomId)
    {
        if (_rooms.TryGetValue(roomId, out var room))
        {
            return room;
        }
        return null;
    }

    public bool RemoveRoom(string roomId)
    {
        return _rooms.TryRemove(roomId, out _);
    }

    public IEnumerable<GameRoom> GetAllRooms() => _rooms.Values;

    public async Task ArchiveMatchAsync(GameRoom room)
    {
        try
        {
            // 1. Calculate ELO Rating changes
            int whiteRatingAfter = room.WhiteRating;
            int blackRatingAfter = room.BlackRating;
            if (!string.IsNullOrEmpty(room.Winner))
            {
                (whiteRatingAfter, blackRatingAfter) = EloCalculator.Calculate(room.WhiteRating, room.BlackRating, room.Winner);
            }

            // 2. Upload complete match logs (move list, settings) to Azure Blob Storage
            string blobUrl = string.Empty;
            try
            {
                var container = _blobServiceClient.GetBlobContainerClient("chess-assets");
                await container.CreateIfNotExistsAsync();

                var blobClient = container.GetBlobClient($"matches/{room.RoomId}.json");
                var matchLog = new
                {
                    MatchId = room.RoomId,
                    WhitePlayer = room.WhitePlayer,
                    BlackPlayer = room.BlackPlayer,
                    Moves = room.MoveHistory,
                    Winner = room.Winner,
                    TerminationReason = room.TerminationReason,
                    MoveCount = room.MoveHistory.Count
                };

                string jsonLog = JsonSerializer.Serialize(matchLog);
                using (var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(jsonLog)))
                {
                    await blobClient.UploadAsync(stream, overwrite: true);
                }
                blobUrl = blobClient.Uri.ToString();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to upload match log to blob storage for room {RoomId}", room.RoomId);
            }

            // 3. Save match metadata and update player rating stats in PostgreSQL
            using (var db = await _dbContextFactory.CreateDbContextAsync())
            {
                var match = new MatchMetadata
                {
                    MatchId = room.RoomId,
                    WhiteUsername = room.WhitePlayer,
                    BlackUsername = room.BlackPlayer,
                    WhiteRatingBefore = room.WhiteRating,
                    BlackRatingBefore = room.BlackRating,
                    WhiteRatingAfter = whiteRatingAfter,
                    BlackRatingAfter = blackRatingAfter,
                    Result = room.Winner ?? "Draw",
                    TerminationReason = room.TerminationReason ?? "Stalemate",
                    StartTime = DateTime.UtcNow - (TimeSpan.FromMinutes(10) - room.WhiteTimeRemaining), // estimate
                    EndTime = DateTime.UtcNow,
                    LogBlobUrl = blobUrl
                };
                db.Matches.Add(match);

                var whiteUser = await db.Users.FindAsync(room.WhitePlayer);
                if (whiteUser != null)
                {
                    whiteUser.Rating = whiteRatingAfter;
                    if (room.Winner == "White") whiteUser.Wins++;
                    else if (room.Winner == "Black") whiteUser.Losses++;
                    else whiteUser.Draws++;
                }

                var blackUser = await db.Users.FindAsync(room.BlackPlayer);
                if (blackUser != null)
                {
                    blackUser.Rating = blackRatingAfter;
                    if (room.Winner == "Black") blackUser.Wins++;
                    else if (room.Winner == "White") blackUser.Losses++;
                    else blackUser.Draws++;
                }

                await db.SaveChangesAsync();
            }

            _logger.LogInformation("Match {RoomId} archived to DB and Blob Storage.", room.RoomId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred while archiving match {RoomId}", room.RoomId);
        }
    }
}
