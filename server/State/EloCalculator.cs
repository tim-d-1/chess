using System;

namespace Server.State;

public static class EloCalculator
{
    public static (int newWhite, int newBlack) Calculate(int whiteRating, int blackRating, string winner, int kFactor = 32)
    {
        double actualWhite = winner == "White" ? 1.0 : (winner == "Black" ? 0.0 : 0.5);
        double actualBlack = winner == "Black" ? 1.0 : (winner == "White" ? 0.0 : 0.5);

        double expectedWhite = 1.0 / (1.0 + Math.Pow(10.0, (blackRating - whiteRating) / 400.0));
        double expectedBlack = 1.0 / (1.0 + Math.Pow(10.0, (whiteRating - blackRating) / 400.0));

        int newWhite = (int)Math.Round(whiteRating + kFactor * (actualWhite - expectedWhite));
        int newBlack = (int)Math.Round(blackRating + kFactor * (actualBlack - expectedBlack));

        return (newWhite, newBlack);
    }
}
