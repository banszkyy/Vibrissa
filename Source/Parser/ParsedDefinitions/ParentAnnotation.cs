using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class ParentAnnotation : IPositioned
{
    public Token Colon { get; }
    public ImmutableArray<Token> Identifiers { get; }

    public Position Position => new Position(Identifiers).Union(Colon);

    public ParentAnnotation(Token colon, ImmutableArray<Token> identifiers)
    {
        Colon = colon;
        Identifiers = identifiers;
    }

    public override string ToString() => $"{Colon} {string.Join(", ", Identifiers)}";
}
