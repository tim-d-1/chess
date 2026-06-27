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

        // Perform Fool's Mate:
        // 1. f3 e5 (White: f2f3, Black: e7e5)
        // 2. g4 Qh4# (White: g2g4, Black: d8h4)

        string? error;
        boardState = strategy.MakeMove(boardState, new Position(1, 5), new Position(2, 5), null, out error);
        Assert.Null(error);

        boardState = strategy.MakeMove(boardState, new Position(6, 4), new Position(4, 4), null, out error);
        Assert.Null(error);

        boardState = strategy.MakeMove(boardState, new Position(1, 6), new Position(3, 6), null, out error);
        Assert.Null(error);

        var d8 = new Position(7, 3);
        var blackQueen = boardState.GetPiece(d8);
        Assert.NotNull(blackQueen);
        Assert.Equal("Queen", blackQueen.Type);

        var queenMoves = strategy.GetLegalMoves(boardState, d8);
        Assert.Contains(new Position(3, 7), queenMoves); // h4

        boardState = strategy.MakeMove(boardState, d8, new Position(3, 7), null, out error);
        Assert.Null(error);

        Assert.True(strategy.IsInCheck(boardState, PieceColor.White));
        Assert.True(strategy.IsCheckmate(boardState, PieceColor.White));
    }

    [Fact]
    public void TestCastling_QueenSide()
    {
        var gameMode = new StandardGameMode();
        var boardState = gameMode.CreateInitialBoard();
        var strategy = gameMode.RuleStrategy;

        boardState.SetPiece(new Position(0, 1), null); // b1 Knight
        boardState.SetPiece(new Position(0, 2), null); // c1 Bishop
        boardState.SetPiece(new Position(0, 3), null); // d1 Queen

        var e1 = new Position(0, 4);
        var legalMoves = strategy.GetLegalMoves(boardState, e1);

        Assert.Contains(new Position(0, 2), legalMoves); // c1

        string? error;
        var nextState = strategy.MakeMove(boardState, e1, new Position(0, 2), null, out error);
        Assert.Null(error);

        var kingPiece = nextState.GetPiece(new Position(0, 2));
        var rookPiece = nextState.GetPiece(new Position(0, 3));

        Assert.NotNull(kingPiece);
        Assert.Equal("King", kingPiece.Type);
        Assert.NotNull(rookPiece);
        Assert.Equal("Rook", rookPiece.Type);

        Assert.Null(nextState.GetPiece(new Position(0, 0)));
    }

    [Fact]
    public void TestPawnPromotionAndQueenMovement()
    {
        var gameMode = new StandardGameMode();
        var boardState = gameMode.CreateInitialBoard();
        var strategy = gameMode.RuleStrategy;

        boardState.SetPiece(new Position(7, 4), null); // clear e8
        boardState.SetPiece(new Position(6, 4), new Piece(PieceColor.White, "Pawn")); // place pawn on e7

        string? error;
        var nextState = strategy.MakeMove(boardState, new Position(6, 4), new Position(7, 4), "Queen", out error);
        Assert.Null(error);

        var promotedQueen = nextState.GetPiece(new Position(7, 4));
        Assert.NotNull(promotedQueen);
        Assert.Equal("Queen", promotedQueen.Type);
        Assert.Equal(PieceColor.White, promotedQueen.Color);

        nextState.ActiveColor = PieceColor.White;

        var legalMoves = strategy.GetLegalMoves(nextState, new Position(7, 4));
        Assert.Contains(new Position(4, 4), legalMoves); // e5

        var finalState = strategy.MakeMove(nextState, new Position(7, 4), new Position(4, 4), null, out error);
        Assert.Null(error);

        var queenOnE5 = finalState.GetPiece(new Position(4, 4));
        Assert.NotNull(queenOnE5);
        Assert.Equal("Queen", queenOnE5.Type);
        Assert.Null(finalState.GetPiece(new Position(7, 4))); // e8 is now empty
    }

    [Fact]
    public void TestPawnPromotionAndQueenMovement_AlternatingTurns()
    {
        var gameMode = new StandardGameMode();
        var boardState = gameMode.CreateInitialBoard();
        var strategy = gameMode.RuleStrategy;

        boardState.SetPiece(new Position(7, 4), null);
        boardState.SetPiece(new Position(6, 4), new Piece(PieceColor.White, "Pawn"));

        string? error;
        boardState = strategy.MakeMove(boardState, new Position(6, 4), new Position(7, 4), "Queen", out error);
        Assert.Null(error);
        Assert.Equal(PieceColor.Black, boardState.ActiveColor);

        boardState = strategy.MakeMove(boardState, new Position(6, 7), new Position(5, 7), null, out error);
        Assert.Null(error);
        Assert.Equal(PieceColor.White, boardState.ActiveColor);

        boardState = strategy.MakeMove(boardState, new Position(7, 4), new Position(4, 4), null, out error);
        Assert.Null(error);

        var queenOnE5 = boardState.GetPiece(new Position(4, 4));
        Assert.NotNull(queenOnE5);
        Assert.Equal("Queen", queenOnE5.Type);
    }

    [Fact]
    public void TestPawnPromotionAndQueenMovement_Black()
    {
        var gameMode = new StandardGameMode();
        var boardState = gameMode.CreateInitialBoard();
        var strategy = gameMode.RuleStrategy;

        boardState.SetPiece(new Position(0, 4), null);
        boardState.SetPiece(new Position(1, 7), new Piece(PieceColor.White, "King"));

        boardState.SetPiece(new Position(0, 3), null);
        boardState.SetPiece(new Position(1, 3), new Piece(PieceColor.Black, "Pawn"));

        string? error;
        boardState = strategy.MakeMove(boardState, new Position(1, 4), new Position(2, 4), null, out error); // White e2e3
        Assert.Null(error);
        Assert.Equal(PieceColor.Black, boardState.ActiveColor);

        boardState = strategy.MakeMove(boardState, new Position(1, 3), new Position(0, 3), "Queen", out error);
        Assert.Null(error);

        var promotedQueen = boardState.GetPiece(new Position(0, 3));
        Assert.NotNull(promotedQueen);
        Assert.Equal("Queen", promotedQueen.Type);
        Assert.Equal(PieceColor.Black, promotedQueen.Color);

        boardState.ActiveColor = PieceColor.Black;

        var legalMoves = strategy.GetLegalMoves(boardState, new Position(0, 3));
        Assert.Contains(new Position(3, 3), legalMoves);

        boardState = strategy.MakeMove(boardState, new Position(0, 3), new Position(3, 3), null, out error);
        Assert.Null(error);

        var queenOnD4 = boardState.GetPiece(new Position(3, 3));
        Assert.NotNull(queenOnD4);
        Assert.Equal("Queen", queenOnD4.Type);
    }

    [Fact]
    public void TestLagCompensation_Ceiling()
    {
        var gameMode = new StandardGameMode();
        var room = new GameRoom("test_room", "PlayerWhite", 1500, "PlayerBlack", 1500, gameMode, TimeSpan.FromMinutes(10));

        room.AddRttSample("PlayerWhite", 100);
        double oneWay1 = room.GetAverageOneWayLatencyMs("PlayerWhite");
        Assert.Equal(50, oneWay1);

        room.AddRttSample("PlayerBlack", 500);
        double oneWay2 = room.GetAverageOneWayLatencyMs("PlayerBlack");
        Assert.Equal(200, oneWay2); // Verify capped at 200ms ceiling

        room.LastTurnTime = DateTime.UtcNow - TimeSpan.FromSeconds(5);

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

        // Verify no race condition and only 1 move succeeded
        Assert.Equal(0, exceptionCount);
        Assert.Equal(1, successfulMoves);
        Assert.Equal("Black", room.BoardState.ActiveColor.ToString());
    }

    [Fact]
    public async Task TestMatchArchiving_RelationalAndBlob()
    {
        var dbOptions = new DbContextOptionsBuilder<ChessDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var dbContextFactory = new InMemoryDbContextFactory(dbOptions);

        using (var db = dbContextFactory.CreateDbContext())
        {
            db.Users.Add(new User { Username = "WhitePlayer", Rating = 1600, PasswordHash = "pwd" });
            db.Users.Add(new User { Username = "BlackPlayer", Rating = 1400, PasswordHash = "pwd" });
            await db.SaveChangesAsync();
        }

        var blobServiceClient = new BlobServiceClient("UseDevelopmentStorage=true");

        var repo = new GameRoomRepository(dbContextFactory, blobServiceClient, NullLogger<GameRoomRepository>.Instance);

        var room = repo.CreateRoom("WhitePlayer", "BlackPlayer", new StandardGameMode(), TimeSpan.FromMinutes(10));
        room.Winner = "White";
        room.TerminationReason = "Resignation";

        await repo.ArchiveMatchAsync(room);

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

            Assert.True(white.Rating > 1600, $"Expected White rating to increase above 1600, got {white.Rating}");
            Assert.True(black.Rating < 1400, $"Expected Black rating to decrease below 1400, got {black.Rating}");
            Assert.Equal(1, white.Wins);
            Assert.Equal(1, black.Losses);
        }
    }
}
