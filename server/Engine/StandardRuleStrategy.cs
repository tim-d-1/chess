using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.Engine;

public class StandardRuleStrategy : IRuleStrategy
{
    public bool IsValidMove(BoardState state, Position from, Position to, string? promotionType, out string? errorMessage)
    {
        errorMessage = null;

        var piece = state.GetPiece(from);
        if (piece == null)
        {
            errorMessage = "No piece at the source position.";
            return false;
        }

        if (piece.Color != state.ActiveColor)
        {
            errorMessage = "It is not this player's turn.";
            return false;
        }

        var legalMoves = GetLegalMoves(state, from);
        if (!legalMoves.Contains(to))
        {
            errorMessage = "Illegal move.";
            return false;
        }

        return true;
    }

    public List<Position> GetLegalMoves(BoardState state, Position from)
    {
        var legalMoves = new List<Position>();
        var piece = state.GetPiece(from);
        if (piece == null || piece.Color != state.ActiveColor) return legalMoves;

        var pseudo = GetPseudoLegalMoves(state, from);
        foreach (var target in pseudo)
        {
            // Execute move on cloned state to verify it does not resolve in check for self
            var nextState = CloneAndExecuteMove(state, from, target, "Queen");
            if (!IsInCheck(nextState, piece.Color))
            {
                legalMoves.Add(target);
            }
        }
        return legalMoves;
    }

    public bool IsInCheck(BoardState state, PieceColor color)
    {
        var kingPos = state.GetKingPosition(color);
        if (kingPos == null) return false;
        var opponentColor = color == PieceColor.White ? PieceColor.Black : PieceColor.White;
        return IsSquareAttacked(state, kingPos, opponentColor);
    }

    public bool IsCheckmate(BoardState state, PieceColor color)
    {
        if (state.ActiveColor != color)
        {
            // In C# board state, active color determines whose turn it is to move. 
            // We evaluate checkmate on the active player.
            return false;
        }

        if (!IsInCheck(state, color)) return false;

        // If in check, check if any piece has at least one legal move
        foreach (var kvp in state.Board)
        {
            if (kvp.Value.Color == color)
            {
                var legal = GetLegalMoves(state, kvp.Key);
                if (legal.Count > 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public bool IsStalemate(BoardState state, PieceColor color)
    {
        if (state.ActiveColor != color) return false;
        if (IsInCheck(state, color)) return false;

        // If not in check, but no legal moves are available
        foreach (var kvp in state.Board)
        {
            if (kvp.Value.Color == color)
            {
                var legal = GetLegalMoves(state, kvp.Key);
                if (legal.Count > 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public BoardState MakeMove(BoardState state, Position from, Position to, string? promotionType, out string? errorMessage)
    {
        if (!IsValidMove(state, from, to, promotionType, out errorMessage))
        {
            return state;
        }

        return CloneAndExecuteMove(state, from, to, promotionType);
    }

    private List<Position> GetPseudoLegalMoves(BoardState state, Position from, bool includeCastling = true)
    {
        var moves = new List<Position>();
        var piece = state.GetPiece(from);
        if (piece == null) return moves;

        var def = PieceDefinitionLoader.GetDefinition(piece.Type);
        if (def == null) return moves;

        int colorMultiplier = piece.Color == PieceColor.White ? 1 : -1;

        // Vector-based movements (King, Knight, Rook, Bishop, Queen)
        if (def.Vectors != null && def.Vectors.Count > 0)
        {
            foreach (var vec in def.Vectors)
            {
                int limit = def.StepLimit;
                if (limit <= 0 || limit > 8) limit = 8; // Sliders

                for (int step = 1; step <= limit; step++)
                {
                    var target = from.Add(vec.Dy * colorMultiplier * step, vec.Dx * step);
                    if (!target.IsValid()) break;

                    var destPiece = state.GetPiece(target);
                    if (destPiece == null)
                    {
                        moves.Add(target);
                        if (def.CanJump) continue; // Knight doesn't get blocked
                    }
                    else
                    {
                        if (destPiece.Color != piece.Color)
                        {
                            moves.Add(target); // Capture
                        }
                        break; // Blocked by any piece
                    }
                }
            }
        }

        // Asymmetric/MoveOnly/CaptureOnly movements (Pawns)
        if (def.MoveOnlyVectors != null && def.MoveOnlyVectors.Count > 0)
        {
            foreach (var vec in def.MoveOnlyVectors)
            {
                var target = from.Add(vec.Dy * colorMultiplier, vec.Dx);
                if (target.IsValid() && state.GetPiece(target) == null)
                {
                    moves.Add(target);

                    // Pawn 2-step first move validation
                    bool isFirstRow = (piece.Color == PieceColor.White && from.Row == 1) ||
                                      (piece.Color == PieceColor.Black && from.Row == 6);
                    if (isFirstRow)
                    {
                        var doubleTarget = from.Add(vec.Dy * 2 * colorMultiplier, vec.Dx);
                        if (doubleTarget.IsValid() && state.GetPiece(doubleTarget) == null)
                        {
                            moves.Add(doubleTarget);
                        }
                    }
                }
            }
        }

        if (def.CaptureOnlyVectors != null && def.CaptureOnlyVectors.Count > 0)
        {
            foreach (var vec in def.CaptureOnlyVectors)
            {
                var target = from.Add(vec.Dy * colorMultiplier, vec.Dx);
                if (target.IsValid())
                {
                    var destPiece = state.GetPiece(target);
                    if (destPiece != null && destPiece.Color != piece.Color)
                    {
                        moves.Add(target);
                    }
                    else if (state.EnPassantTarget != null && target == state.EnPassantTarget)
                    {
                        moves.Add(target);
                    }
                }
            }
        }

        // Add Castling if it's King
        if (includeCastling && piece.Type.Equals("King", StringComparison.OrdinalIgnoreCase))
        {
            AddCastlingMoves(state, from, piece.Color, moves);
        }

        return moves;
    }

    private void AddCastlingMoves(BoardState state, Position from, PieceColor color, List<Position> moves)
    {
        int row = color == PieceColor.White ? 0 : 7;
        var rights = state.CastlingRights;

        if (from.Row != row || from.Col != 4) return;

        var opponentColor = color == PieceColor.White ? PieceColor.Black : PieceColor.White;

        // KingSide
        bool canKingSide = color == PieceColor.White ? rights.WhiteKingSide : rights.BlackKingSide;
        if (canKingSide)
        {
            var fSquare = new Position(row, 5);
            var gSquare = new Position(row, 6);
            if (state.GetPiece(fSquare) == null && state.GetPiece(gSquare) == null)
            {
                if (!IsInCheck(state, color) &&
                    !IsSquareAttacked(state, fSquare, opponentColor) &&
                    !IsSquareAttacked(state, gSquare, opponentColor))
                {
                    moves.Add(gSquare);
                }
            }
        }

        // QueenSide
        bool canQueenSide = color == PieceColor.White ? rights.WhiteQueenSide : rights.BlackQueenSide;
        if (canQueenSide)
        {
            var dSquare = new Position(row, 3);
            var cSquare = new Position(row, 2);
            var bSquare = new Position(row, 1);
            if (state.GetPiece(dSquare) == null && state.GetPiece(cSquare) == null && state.GetPiece(bSquare) == null)
            {
                if (!IsInCheck(state, color) &&
                    !IsSquareAttacked(state, dSquare, opponentColor) &&
                    !IsSquareAttacked(state, cSquare, opponentColor))
                {
                    moves.Add(cSquare);
                }
            }
        }
    }

    public bool IsSquareAttacked(BoardState state, Position square, PieceColor attackerColor)
    {
        foreach (var kvp in state.Board)
        {
            if (kvp.Value.Color == attackerColor)
            {
                var moves = GetPseudoLegalMoves(state, kvp.Key, includeCastling: false);
                if (moves.Contains(square))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private BoardState CloneAndExecuteMove(BoardState state, Position from, Position to, string? promotionType)
    {
        var nextState = state.Clone();
        var piece = nextState.GetPiece(from);
        if (piece == null) return nextState;

        // En Passant capture execution
        if (piece.Type.Equals("Pawn", StringComparison.OrdinalIgnoreCase) && nextState.EnPassantTarget != null && to == nextState.EnPassantTarget)
        {
            int capturedPawnRow = from.Row;
            var capturedPos = new Position(capturedPawnRow, to.Col);
            nextState.SetPiece(capturedPos, null);
        }

        // Castling execution
        if (piece.Type.Equals("King", StringComparison.OrdinalIgnoreCase) && Math.Abs(from.Col - to.Col) == 2)
        {
            int row = from.Row;
            if (to.Col == 6) // KingSide
            {
                var rook = nextState.GetPiece(new Position(row, 7));
                nextState.SetPiece(new Position(row, 5), rook);
                nextState.SetPiece(new Position(row, 7), null);
            }
            else if (to.Col == 2) // QueenSide
            {
                var rook = nextState.GetPiece(new Position(row, 0));
                nextState.SetPiece(new Position(row, 3), rook);
                nextState.SetPiece(new Position(row, 0), null);
            }
        }

        // Set next EnPassantTarget if Pawn moves 2 steps
        Position? nextEnPassantTarget = null;
        if (piece.Type.Equals("Pawn", StringComparison.OrdinalIgnoreCase) && Math.Abs(from.Row - to.Row) == 2)
        {
            int intermediateRow = (from.Row + to.Row) / 2;
            nextEnPassantTarget = new Position(intermediateRow, from.Col);
        }
        nextState.EnPassantTarget = nextEnPassantTarget;

        // Promotion handling
        var finalPiece = piece;
        bool isPromotionRow = (piece.Color == PieceColor.White && to.Row == 7) ||
                               (piece.Color == PieceColor.Black && to.Row == 0);
        if (piece.Type.Equals("Pawn", StringComparison.OrdinalIgnoreCase) && isPromotionRow)
        {
            string promo = string.IsNullOrWhiteSpace(promotionType) ? "Queen" : promotionType;
            promo = char.ToUpper(promo[0]) + promo.Substring(1).ToLower();
            finalPiece = new Piece(piece.Color, promo);
        }

        // Move piece
        nextState.SetPiece(from, null);
        nextState.SetPiece(to, finalPiece);

        // Update Castling Rights
        bool wks = nextState.CastlingRights.WhiteKingSide;
        bool wqs = nextState.CastlingRights.WhiteQueenSide;
        bool bks = nextState.CastlingRights.BlackKingSide;
        bool bqs = nextState.CastlingRights.BlackQueenSide;

        if (piece.Type.Equals("King", StringComparison.OrdinalIgnoreCase))
        {
            if (piece.Color == PieceColor.White) { wks = false; wqs = false; }
            else { bks = false; bqs = false; }
        }
        else if (piece.Type.Equals("Rook", StringComparison.OrdinalIgnoreCase))
        {
            if (from.Row == 0 && from.Col == 7) wks = false;
            else if (from.Row == 0 && from.Col == 0) wqs = false;
            else if (from.Row == 7 && from.Col == 7) bks = false;
            else if (from.Row == 7 && from.Col == 0) bqs = false;
        }

        // Revoke castling rights if a rook is captured on its starting square
        if (to.Row == 0 && to.Col == 7) wks = false;
        else if (to.Row == 0 && to.Col == 0) wqs = false;
        else if (to.Row == 7 && to.Col == 7) bks = false;
        else if (to.Row == 7 && to.Col == 0) bqs = false;

        nextState.CastlingRights = new CastlingRights(wks, wqs, bks, bqs);

        // Update halfmove clock (50-move rule timer)
        bool isCapture = state.GetPiece(to) != null;
        if (piece.Type.Equals("Pawn", StringComparison.OrdinalIgnoreCase) || isCapture)
        {
            nextState.HalfmoveClock = 0;
        }
        else
        {
            nextState.HalfmoveClock++;
        }

        // Increment FullmoveNumber and swap ActiveColor
        if (nextState.ActiveColor == PieceColor.Black)
        {
            nextState.FullmoveNumber++;
        }
        nextState.ActiveColor = nextState.ActiveColor == PieceColor.White ? PieceColor.Black : PieceColor.White;

        return nextState;
    }
}
