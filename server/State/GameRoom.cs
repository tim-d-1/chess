using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Server.Engine;

namespace Server.State;

public class GameRoom
{
    public string RoomId { get; }
    public string WhitePlayer { get; }
    public string BlackPlayer { get; }
    public int WhiteRating { get; }
    public int BlackRating { get; }

    public BoardState BoardState { get; set; }
    public IGameMode GameMode { get; }

    public TimeSpan WhiteTimeRemaining { get; set; }
    public TimeSpan BlackTimeRemaining { get; set; }
    public DateTime? LastTurnTime { get; set; }

    public bool IsActive { get; set; } = true;
    public bool IsFinished { get; set; } = false;
    public string? Winner { get; set; } // "White", "Black", "Draw"
    public string? TerminationReason { get; set; } // "Checkmate", "Resignation", "Timeout", "DrawOffer", "Stalemate"

    public List<string> MoveHistory { get; } = new();

    // SemaphoreSlim async lock to guarantee single-threaded updates per game room
    public SemaphoreSlim Lock { get; } = new(1, 1);

    private readonly ConcurrentDictionary<string, List<double>> _playerRtts = new(StringComparer.OrdinalIgnoreCase);

    public GameRoom(string roomId, string whitePlayer, int whiteRating, string blackPlayer, int blackRating, IGameMode gameMode, TimeSpan initialTimeLimit)
    {
        RoomId = roomId;
        WhitePlayer = whitePlayer;
        WhiteRating = whiteRating;
        BlackPlayer = blackPlayer;
        BlackRating = blackRating;
        GameMode = gameMode;
        BoardState = gameMode.CreateInitialBoard();
        WhiteTimeRemaining = initialTimeLimit;
        BlackTimeRemaining = initialTimeLimit;
        LastTurnTime = DateTime.UtcNow;
    }

    public void AddRttSample(string username, double rttMs)
    {
        _playerRtts.AddOrUpdate(
            username,
            new List<double> { rttMs },
            (_, list) =>
            {
                lock (list)
                {
                    list.Add(rttMs);
                    // Keep last 10 samples
                    if (list.Count > 10) list.RemoveAt(0);
                }
                return list;
            });
    }

    public double GetAverageOneWayLatencyMs(string username)
    {
        if (_playerRtts.TryGetValue(username, out var list))
        {
            lock (list)
            {
                if (list.Count > 0)
                {
                    double avgRtt = list.Average();
                    double oneWay = avgRtt / 2.0;
                    // Cap lag compensation at 200ms
                    return Math.Min(oneWay, 200.0);
                }
            }
        }
        return 0;
    }

    public void UpdateClocks()
    {
        if (!IsActive || IsFinished || LastTurnTime == null) return;

        var now = DateTime.UtcNow;
        var elapsed = now - LastTurnTime.Value;

        if (BoardState.ActiveColor == PieceColor.White)
        {
            WhiteTimeRemaining -= elapsed;
            if (WhiteTimeRemaining <= TimeSpan.Zero)
            {
                WhiteTimeRemaining = TimeSpan.Zero;
                TriggerTimeout("Black");
            }
        }
        else
        {
            BlackTimeRemaining -= elapsed;
            if (BlackTimeRemaining <= TimeSpan.Zero)
            {
                BlackTimeRemaining = TimeSpan.Zero;
                TriggerTimeout("White");
            }
        }

        LastTurnTime = now;
    }

    public bool ProcessMove(string player, Position from, Position to, string? promotionPiece, out string? errorMessage)
    {
        errorMessage = null;

        if (!IsActive || IsFinished)
        {
            errorMessage = "Game is not active.";
            return false;
        }

        bool isWhite = player.Equals(WhitePlayer, StringComparison.OrdinalIgnoreCase);
        bool isBlack = player.Equals(BlackPlayer, StringComparison.OrdinalIgnoreCase);

        if (!isWhite && !isBlack)
        {
            errorMessage = "Player is not in this game.";
            return false;
        }

        var activeColor = BoardState.ActiveColor;
        if ((activeColor == PieceColor.White && !isWhite) || (activeColor == PieceColor.Black && !isBlack))
        {
            errorMessage = "It is not your turn.";
            return false;
        }

        // Apply Server-side elapsed time update with one-way latency credit
        var now = DateTime.UtcNow;
        if (LastTurnTime != null)
        {
            var serverElapsed = now - LastTurnTime.Value;
            double latencyMs = GetAverageOneWayLatencyMs(player);
            var latencyCredit = TimeSpan.FromMilliseconds(latencyMs);

            var netElapsed = serverElapsed - latencyCredit;
            if (netElapsed < TimeSpan.Zero) netElapsed = TimeSpan.Zero;

            if (activeColor == PieceColor.White)
            {
                WhiteTimeRemaining -= netElapsed;
                if (WhiteTimeRemaining <= TimeSpan.Zero)
                {
                    WhiteTimeRemaining = TimeSpan.Zero;
                    TriggerTimeout("Black");
                    errorMessage = "Time expired.";
                    return false;
                }
            }
            else
            {
                BlackTimeRemaining -= netElapsed;
                if (BlackTimeRemaining <= TimeSpan.Zero)
                {
                    BlackTimeRemaining = TimeSpan.Zero;
                    TriggerTimeout("White");
                    errorMessage = "Time expired.";
                    return false;
                }
            }
        }

        // Execute move on the BoardState
        var ruleStrategy = GameMode.RuleStrategy;
        var nextBoardState = ruleStrategy.MakeMove(BoardState, from, to, promotionPiece, out errorMessage);
        if (errorMessage != null)
        {
            return false;
        }

        BoardState = nextBoardState;
        MoveHistory.Add($"{from}{to}{(string.IsNullOrEmpty(promotionPiece) ? "" : promotionPiece.ToLower()[0].ToString())}");
        LastTurnTime = now;

        var nextActiveColor = BoardState.ActiveColor;
        if (ruleStrategy.IsCheckmate(BoardState, nextActiveColor))
        {
            IsFinished = true;
            IsActive = false;
            Winner = nextActiveColor == PieceColor.White ? "Black" : "White";
            TerminationReason = "Checkmate";
        }
        else if (ruleStrategy.IsStalemate(BoardState, nextActiveColor))
        {
            IsFinished = true;
            IsActive = false;
            Winner = "Draw";
            TerminationReason = "Stalemate";
        }

        return true;
    }

    public void Resign(string player)
    {
        if (!IsActive || IsFinished) return;

        IsFinished = true;
        IsActive = false;

        bool isWhite = player.Equals(WhitePlayer, StringComparison.OrdinalIgnoreCase);
        Winner = isWhite ? "Black" : "White";
        TerminationReason = "Resignation";
    }

    private void TriggerTimeout(string winner)
    {
        IsFinished = true;
        IsActive = false;
        Winner = winner;
        TerminationReason = "Timeout";
    }
}
