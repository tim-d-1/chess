namespace Server.Engine;

public record Position(int Row, int Col)
{
    public bool IsValid() => Row >= 0 && Row < 8 && Col >= 0 && Col < 8;

    public Position Add(int dRow, int dCol) => new Position(Row + dRow, Col + dCol);

    public override string ToString()
    {
        char colChar = (char)('a' + Col);
        int rowNum = Row + 1;
        return $"{colChar}{rowNum}";
    }

    public static Position? Parse(string notation)
    {
        if (string.IsNullOrWhiteSpace(notation) || notation.Length != 2) return null;
        int col = notation[0] - 'a';
        int row = notation[1] - '1';
        var pos = new Position(row, col);
        return pos.IsValid() ? pos : null;
    }
}
