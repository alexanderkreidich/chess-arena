namespace Chess.Core.Bots;

public sealed class RandomBot : IChessBot
{
    public Move ChooseMove(Position position) =>
        position.LegalMoves[Random.Shared.Next(position.LegalMoves.Count)];
}
