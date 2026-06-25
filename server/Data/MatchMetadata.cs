using System.ComponentModel.DataAnnotations;

namespace Server.Data;

public class MatchMetadata
{
    [Key]
    public string MatchId { get; set; } = string.Empty;

    public string WhiteUsername { get; set; } = string.Empty;
    public string BlackUsername { get; set; } = string.Empty;

    public int WhiteRatingBefore { get; set; }
    public int BlackRatingBefore { get; set; }

    public int? WhiteRatingAfter { get; set; }
    public int? BlackRatingAfter { get; set; }

    public string Result { get; set; } = string.Empty; // "WhiteWin", "BlackWin", "Draw"
    public string TerminationReason { get; set; } = string.Empty; // "Checkmate", "Resignation", "Timeout", "DrawOffer", "Stalemate"

    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }

    public string LogBlobUrl { get; set; } = string.Empty;
}
