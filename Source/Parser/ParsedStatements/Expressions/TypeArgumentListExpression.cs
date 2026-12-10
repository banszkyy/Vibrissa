using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class TemplateArgumentListExpression : Statement
{
    public ImmutableArray<TemplateArgumentExpression> Arguments { get; }
    public ImmutableArray<Token> Commas { get; }
    public TokenPair Brackets { get; }

    public override Position Position => new Position(Arguments).Union(Brackets);

    public TemplateArgumentListExpression(
        ImmutableArray<TemplateArgumentExpression> arguments,
        ImmutableArray<Token> commas,
        TokenPair brackets,
        Uri file) : base(file)
    {
        Arguments = arguments;
        Commas = commas;
        Brackets = brackets;
    }

    public override string ToString() => $"<{string.Join(", ", Arguments)}>";
}
