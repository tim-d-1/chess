namespace Server.Engine;

public class BoardState
{
    public Dictionary<Position, Piece> Board { get; set; } = new();
    public PieceColor ActiveColor { get; set; } = PieceColor.White;
    public CastlingRights CastlingRights { get; set; } = new();
    public Position? EnPassantTarget { get; set; }
    public int HalfmoveClock { get; set; } = 0;
    public int FullmoveNumber { get; set; } = 1;

    public Piece? GetPiece(Position pos)
    {
        if (Board.TryGetValue(pos, out var piece))
        {
            return piece;
        }
        return null;
    }

    public void SetPiece(Position pos, Piece? piece)
    {
        if (piece == null)
        {
            Board.Remove(pos);
        }
        else
        {
            Board[pos] = piece;
        }
    }

    public Position? GetKingPosition(PieceColor color)
    {
        foreach (var kvp in Board)
        {
            if (kvp.Value.Color == color && kvp.Value.Type.Equals("King", StringComparison.OrdinalIgnoreCase))
            {
                return kvp.Key;
            }
        }
        return null;
    }

    public BoardState Clone()
    {
        var clonedBoard = new Dictionary<Position, Piece>();
        foreach (var kvp in Board)
        {
            clonedBoard[kvp.Key with { }] = kvp.Value with { };
        }
        return new BoardState
        {
            Board = clonedBoard,
            ActiveColor = ActiveColor,
            CastlingRights = CastlingRights with { },
            EnPassantTarget = EnPassantTarget != null ? EnPassantTarget with { } : null,
            HalfmoveClock = HalfmoveClock,
            FullmoveNumber = FullmoveNumber
        };
    }
}
