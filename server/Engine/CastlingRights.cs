namespace Server.Engine;

public record CastlingRights(
    bool WhiteKingSide = true,
    bool WhiteQueenSide = true,
    bool BlackKingSide = true,
    bool BlackQueenSide = true
);
