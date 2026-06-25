namespace Server.Engine;

public interface IGameMode
{
    string Name { get; }
    IRuleStrategy RuleStrategy { get; }
    BoardState CreateInitialBoard();
}
