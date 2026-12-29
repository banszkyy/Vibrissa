using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class AliasDefinition :
    INode,
    IPositioned,
    IInFile,
    IDefinition,
    ILocated,
    IIdentifiable<Token>,
    IExportable,
    IHaveAttributes
{
    public ImmutableArray<AttributeDecorator> Attributes { get; }
    public ImmutableArray<Token> Modifiers { get; }
    public Token Keyword { get; }
    public Token Identifier { get; }
    public TypeInstance Value { get; }
    public Uri File { get; }

    public Position Position => new Position(Keyword, Identifier, Value).Union(Attributes);
    public Location Location => new(Position, File);
    public bool IsExported => Modifiers.Contains(ProtectionKeywords.Export);

    AttributeScope IHaveAttributes.AttributeUsageKind => AttributeScope.TypeAlias;

    public AliasDefinition(ImmutableArray<AttributeDecorator> attributes, ImmutableArray<Token> modifiers, Token keyword, Token identifier, TypeInstance value, Uri file)
    {
        Attributes = attributes;
        Modifiers = modifiers;
        Keyword = keyword;
        Identifier = identifier;
        Value = value;
        File = file;
    }

    public AliasDefinition(AliasDefinition other)
    {
        Attributes = other.Attributes;
        Modifiers = other.Modifiers;
        Keyword = other.Keyword;
        Identifier = other.Identifier;
        Value = other.Value;
        File = other.File;
    }

    public override string ToString() => $"{DeclarationKeywords.Alias} {Identifier} = {Value}";
}
