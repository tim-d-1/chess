using System.Text.Json.Serialization;

namespace Server.Engine;

public class PieceDefinition
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("stepLimit")]
    public int StepLimit { get; set; } = 1;

    [JsonPropertyName("canJump")]
    public bool CanJump { get; set; }

    [JsonPropertyName("vectors")]
    public List<PieceVector> Vectors { get; set; } = new();

    [JsonPropertyName("moveOnlyVectors")]
    public List<PieceVector> MoveOnlyVectors { get; set; } = new();

    [JsonPropertyName("captureOnlyVectors")]
    public List<PieceVector> CaptureOnlyVectors { get; set; } = new();
}
