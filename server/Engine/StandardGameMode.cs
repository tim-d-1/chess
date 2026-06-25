using System.Collections.Generic;

namespace Server.Engine;

public class StandardGameMode : IGameMode
{
    public string Name => "Standard";
    public IRuleStrategy RuleStrategy { get; } = new StandardRuleStrategy();

    public BoardState CreateInitialBoard()
    {
        var board = new Dictionary<Position, Piece>();

        // Set up White pieces
        board[new Position(0, 0)] = new Piece(PieceColor.White, "Rook");
        board[new Position(0, 1)] = new Piece(PieceColor.White, "Knight");
        board[new Position(0, 2)] = new Piece(PieceColor.White, "Bishop");
        board[new Position(0, 3)] = new Piece(PieceColor.White, "Queen");
        board[new Position(0, 4)] = new Piece(PieceColor.White, "King");
        board[new Position(0, 5)] = new Piece(PieceColor.White, "Bishop");
        board[new Position(0, 6)] = new Piece(PieceColor.White, "Knight");
        board[new Position(0, 7)] = new Piece(PieceColor.White, "Rook");

        for (int col = 0; col < 8; col++)
        {
            board[new Position(1, col)] = new Piece(PieceColor.White, "Pawn");
        }

        // Set up Black pieces
        board[new Position(7, 0)] = new Piece(PieceColor.Black, "Rook");
        board[new Position(7, 1)] = new Piece(PieceColor.Black, "Knight");
        board[new Position(7, 2)] = new Piece(PieceColor.Black, "Bishop");
        board[new Position(7, 3)] = new Piece(PieceColor.Black, "Queen");
        board[new Position(7, 4)] = new Piece(PieceColor.Black, "King");
        board[new Position(7, 5)] = new Piece(PieceColor.Black, "Bishop");
        board[new Position(7, 6)] = new Piece(PieceColor.Black, "Knight");
        board[new Position(7, 7)] = new Piece(PieceColor.Black, "Rook");

        for (int col = 0; col < 8; col++)
        {
            board[new Position(6, col)] = new Piece(PieceColor.Black, "Pawn");
        }

        return new BoardState
        {
            Board = board,
            ActiveColor = PieceColor.White,
            CastlingRights = new CastlingRights(true, true, true, true),
            EnPassantTarget = null,
            HalfmoveClock = 0,
            FullmoveNumber = 1
        };
    }
}
