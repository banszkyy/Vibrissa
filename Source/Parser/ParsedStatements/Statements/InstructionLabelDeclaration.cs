using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class InstructionLabelDeclaration : Statement,
    IHaveAttributes
{
    public ImmutableArray<AttributeDecorator> Attributes { get; }
    public Token Identifier { get; }
    public Token Colon { get; }

    public string? ExposedFunctionName =>
        Attributes.TryGetAttribute(AttributeConstants.ExposeIdentifier, out AttributeDecorator? attribute)
            ? attribute.TryGetValue(out string? name) ? name : Identifier.Content
            : null;

    public override Position Position => new Position(
        Identifier,
        Colon
    ).Union(Attributes);

    public AttributeScope AttributeUsageKind => AttributeScope.Label;

    public InstructionLabelDeclaration(
        ImmutableArray<AttributeDecorator> attributes,
        Token identifier,
        Token colon,
        Uri file) : base(file)
    {
        Attributes = attributes;
        Identifier = identifier;
        Colon = colon;
    }

    public InstructionLabelDeclaration(InstructionLabelDeclaration other) : base(other.File)
    {
        Identifier = other.Identifier;
        Colon = other.Colon;
    }

    public override string ToString() => $"{Identifier}{Colon}";
}
