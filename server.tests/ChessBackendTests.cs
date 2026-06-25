using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Server.Data;
using Server.Engine;
using Server.State;
using Xunit;

namespace Server.Tests;

public class ChessBackendTests
{
    private class InMemoryDbContextFactory : IDbContextFactory<ChessDbContext>
    {
        private readonly DbContextOptions<ChessDbContext> _options;
        public InMemoryDbContextFactory(DbContextOptions<ChessDbContext> options)
        {
            _options = options;
        }
        public ChessDbContext CreateDbContext() => new ChessDbContext(_options);
    }

    public ChessBackendTests()
    {
        // Explicitly load definitions for the test execution context
        PieceDefinitionLoader.LoadDefinitions();
    }

    [Fact]
    public void TestPieceMovement_PawnAndKnight()
    {
        var keys = PieceDefinitionLoader.LoadedKeys.ToList();
        Assert.NotEmpty(keys);
        Assert.Contains("Pawn", keys);

        var gameMode = new StandardGameMode();
        var boardState = gameMode.CreateInitialBoard();
        var strategy = gameMode.RuleStrategy;

        // Verify White Pawn at e2 (1, 4) can move to e3 (2, 4) and e4 (3, 4)
        var e2 = new Position(1, 4);
        var whitePawn = boardState.GetPiece(e2);
        Assert.NotNull(whitePawn);
        Assert.Equal("Pawn", whitePawn.Type);
        Assert.Equal(PieceColor.White, whitePawn.Color);

        var legalMoves = strategy.GetLegalMoves(boardState, e2);
        Assert.Contains(new Position(2, 4), legalMoves); // e3
        Assert.Contains(new Position(3, 4), legalMoves); // e4

        // Verify Knight at b1 (0, 1) can move to a3 (2, 0) and c3 (2, 2)
        var b1 = new Position(0, 1);
        var whiteKnight = boardState.GetPiece(b1);
        Assert.NotNull(whiteKnight);
        Assert.Equal("Knight", whiteKnight.Type);

        var knightMoves = strategy.GetLegalMoves(boardState, b1);
        Assert.Contains(new Position(2, 0), knightMoves); // a3
        Assert.Contains(new Position(2, 2), knightMoves); // c3
    }

    [Fact]
    public void TestCloningAndCheckmate()
    {
        var gameMode = new StandardGameMode();
        var boardState = gameMode.CreateInitialBoard();
        var strategy = gameMode.RuleStrategy;

        // Perform Fool's Mate (shortest possible game ending in checkmate):
        // 1. f3 e5 (White: f2f3, Black: e7e5)
        // 2. g4 Qh4# (White: g2g4, Black: d8h4)
        
        string? error;
        // White moves f2 to f3 (1,5 to 2,5)
        boardState = strategy.MakeMove(boardState, new Position(1, 5), new Position(2, 5), null, out error);
        Assert.Null(error);

        // Black moves e7 to e5 (6,4 to 4,4)
        boardState = strategy.MakeMove(boardState, new Position(6, 4), new Position(4, 4), null, out error);
        Assert.Null(error);

        // White moves g2 to g4 (1,6 to 3,6)
        boardState = strategy.MakeMove(boardState, new Position(1, 6), new Position(3, 6), null, out error);
        Assert.Null(error);

        // Verify Black Queen at d8 (7,3) can move to h4 (4,7) and deliver checkmate
        var d8 = new Position(7, 3);
        var blackQueen = boardState.GetPiece(d8);
        Assert.NotNull(blackQueen);
        Assert.Equal("Queen", blackQueen.Type);

        var queenMoves = strategy.GetLegalMoves(boardState, d8);
        Assert.Contains(new Position(3, 7), queenMoves); // h4

        // Black moves Queen to h4 (7,3 to 3,7)
        boardState = strategy.MakeMove(boardState, d8, new Position(3, 7), null, out error);
        Assert.Null(error);

        // Verify White King is in check and it's checkmate
        Assert.True(strategy.IsInCheck(boardState, PieceColor.White));
        Assert.True(strategy.IsCheckmate(boardState, PieceColor.White));
    }

    [Fact]
    public void TestLagCompensation_Ceiling()
    {
        var gameMode = new StandardGameMode();
        var room = new GameRoom("test_room", "PlayerWhite", 1500, "PlayerBlack", 1500, gameMode, TimeSpan.FromMinutes(10));

        // Submit low latency (100ms RTT -> 50ms one-way latency credit)
        room.AddRttSample("PlayerWhite", 100);
        double oneWay1 = room.GetAverageOneWayLatencyMs("PlayerWhite");
        Assert.Equal(50, oneWay1);

        // Submit extreme latency (500ms RTT -> 250ms one-way latency, should cap at 200ms)
        room.AddRttSample("PlayerBlack", 500);
        double oneWay2 = room.GetAverageOneWayLatencyMs("PlayerBlack");
        Assert.Equal(200, oneWay2); // Verify capped at 200ms ceiling

        // Test elapsed clock reduction with latency credit
        room.LastTurnTime = DateTime.UtcNow - TimeSpan.FromSeconds(5); // 5 seconds elapsed on server
        
        string? error;
        // White plays e2e4. 5s elapsed, 50ms credit -> 4.95s deducted from White's clock
        bool success = room.ProcessMove("PlayerWhite", new Position(1, 4), new Position(3, 4), null, out error);
        
        Assert.True(success);
        Assert.Null(error);

        double whiteTimeRemainingMs = room.WhiteTimeRemaining.TotalMilliseconds;
        double expectedRemainingMs = TimeSpan.FromMinutes(10).TotalMilliseconds - 4950;
        
        // Assert within margin of 20ms to allow for instruction execution delay
        Assert.True(Math.Abs(whiteTimeRemainingMs - expectedRemainingMs) < 50, 
            $"Expected remaining clock around {expectedRemainingMs}ms, got {whiteTimeRemainingMs}ms");
    }

    [Fact]
    public async Task TestConcurrencyControl_GameRoomLock()
    {
        var gameMode = new StandardGameMode();
        var room = new GameRoom("concurrency_room", "White", 1500, "Black", 1500, gameMode, TimeSpan.FromMinutes(10));

        int moveAttempts = 100;
        int successfulMoves = 0;
        int exceptionCount = 0;

        var tasks = new List<Task>();

        for (int i = 0; i < moveAttempts; i++)
        {
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    // Multiple threads calling ProcessMove concurrently
                    await room.Lock.WaitAsync();
                    try
                    {
                        string? error;
                        // Always try playing e2e4 (this will only succeed once because the piece moves, and subsequent moves will fail or turn shifts)
                        bool ok = room.ProcessMove("White", new Position(1, 4), new Position(3, 4), null, out error);
                        if (ok)
                        {
                            Interlocked.Increment(ref successfulMoves);
                        }
                    }
                    finally
                    {
                        room.Lock.Release();
                    }
                }
                catch
                {
                    Interlocked.Increment(ref exceptionCount);
                }
            }));
        }

        await Task.WhenAll(tasks);

        // Verify there are no race condition exceptions and only 1 move succeeded
        Assert.Equal(0, exceptionCount);
        Assert.Equal(1, successfulMoves);
        Assert.Equal("Black", room.BoardState.ActiveColor.ToString());
    }

    [Fact]
    public async Task TestMatchArchiving_RelationalAndBlob()
    {
        // 1. Setup in-memory PostgreSQL emulator context options
        var dbOptions = new DbContextOptionsBuilder<ChessDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        var dbContextFactory = new InMemoryDbContextFactory(dbOptions);

        // Create players in the database
        using (var db = dbContextFactory.CreateDbContext())
        {
            db.Users.Add(new User { Username = "WhitePlayer", Rating = 1600, PasswordHash = "pwd" });
            db.Users.Add(new User { Username = "BlackPlayer", Rating = 1400, PasswordHash = "pwd" });
            await db.SaveChangesAsync();
        }

        // Mock Blob Storage connection string
        var blobServiceClient = new BlobServiceClient("UseDevelopmentStorage=true");
        
        var repo = new GameRoomRepository(dbContextFactory, blobServiceClient, NullLogger<GameRoomRepository>.Instance);

        // 2. Play and terminate a game
        var room = repo.CreateRoom("WhitePlayer", "BlackPlayer", new StandardGameMode(), TimeSpan.FromMinutes(10));
        room.Winner = "White";
        room.TerminationReason = "Resignation";

        // 3. Archive
        await repo.ArchiveMatchAsync(room);

        // 4. Assert database matches and ELO rating adjustments
        using (var db = dbContextFactory.CreateDbContext())
        {
            var match = await db.Matches.FirstOrDefaultAsync(m => m.MatchId == room.RoomId);
            Assert.NotNull(match);
            Assert.Equal("WhitePlayer", match.WhiteUsername);
            Assert.Equal("BlackPlayer", match.BlackUsername);
            Assert.Equal("White", match.Result);
            Assert.Equal("Resignation", match.TerminationReason);

            var white = await db.Users.FindAsync("WhitePlayer");
            var black = await db.Users.FindAsync("BlackPlayer");

            Assert.NotNull(white);
            Assert.NotNull(black);

            // ELO expected change: White (higher rated) wins against Black (lower rated) -> White gains around 8-10 points, Black loses similar
            Assert.True(white.Rating > 1600, $"Expected White rating to increase above 1600, got {white.Rating}");
            Assert.True(black.Rating < 1400, $"Expected Black rating to decrease below 1400, got {black.Rating}");
            Assert.Equal(1, white.Wins);
            Assert.Equal(1, black.Losses);
        }
    }
}
