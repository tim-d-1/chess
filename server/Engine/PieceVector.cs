using System.Text.Json.Serialization;

namespace Server.Engine;

public record PieceVector(
    [property: JsonPropertyName("dx")] int Dx,
    [property: JsonPropertyName("dy")] int Dy
);
