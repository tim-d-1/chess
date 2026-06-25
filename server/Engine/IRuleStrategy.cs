using System.Collections.Generic;

namespace Server.Engine;

public interface IRuleStrategy
{
    bool IsValidMove(BoardState state, Position from, Position to, string? promotionType, out string? errorMessage);
    List<Position> GetLegalMoves(BoardState state, Position from);
    bool IsInCheck(BoardState state, PieceColor color);
    bool IsCheckmate(BoardState state, PieceColor color);
    bool IsStalemate(BoardState state, PieceColor color);
    BoardState MakeMove(BoardState state, Position from, Position to, string? promotionType, out string? errorMessage);
}
