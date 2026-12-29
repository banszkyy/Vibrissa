using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class EnumDefinition :
    INode,
    IPositioned,
    IDefinition,
    IIdentifiable<Token>,
    IExportable,
    IHaveAttributes,
    ILocated
{
    public ImmutableArray<AttributeDecorator> Attributes { get; }
    public ImmutableArray<Token> Modifiers { get; }
    public Token Keyword { get; }
    public TypeInstance? Type { get; }
    public Token Identifier { get; }
    public ImmutableArray<EnumMemberDefinition> Members { get; }
    public TokenPair Brackets { get; }
    public Uri File { get; }

    public Position Position => new Position(Members).Union(Brackets, Keyword, Identifier).Union(Attributes);
    public Location Location => new(Position, File);
    public bool IsExported => Modifiers.Contains(ProtectionKeywords.Export);

    AttributeScope IHaveAttributes.AttributeUsageKind => AttributeScope.Enum;

    public EnumDefinition(ImmutableArray<AttributeDecorator> attributes, ImmutableArray<Token> modifiers, Token keyword, TypeInstance? type, Token identifier, ImmutableArray<EnumMemberDefinition> members, Uri file, TokenPair brackets)
    {
        Attributes = attributes;
        Modifiers = modifiers;
        Keyword = keyword;
        Type = type;
        Identifier = identifier;
        Members = members;
        File = file;
        Brackets = brackets;
    }
}
