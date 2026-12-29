using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class FieldDefinition :
    INode,
    IPositioned,
    IInContext<StructDefinition>,
    IIdentifiable<Token>,
    IHaveAttributes,
    ILocated,
    IInFile
{
    /// <summary>
    /// Set by the <see cref="StructDefinition"/>
    /// </summary>
    [NotNull] public StructDefinition? Context { get; set; }

    public ImmutableArray<AttributeDecorator> Attributes { get; }
    public ImmutableArray<Token> Modifiers { get; }
    public TypeInstance Type { get; }
    public Token Identifier { get; }
    public Token? Semicolon { get; set; }

    public Position Position => new Position(Identifier, Type).Union(Modifiers).Union(Attributes);
    public Protection Protection
    {
        get
        {
            foreach (Token modifier in Modifiers)
            {
                switch (modifier.Content)
                {
                    case ProtectionKeywords.Private: return Protection.Private;
                    default: break;
                }
            }
            return Protection.Public;
        }
    }

    public Uri File => Context.File;
    public Location Location => new(Position, Context.File);

    AttributeScope IHaveAttributes.AttributeUsageKind => AttributeScope.Field;

    public FieldDefinition(FieldDefinition other)
    {
        Identifier = other.Identifier;
        Type = other.Type;
        Modifiers = other.Modifiers;
        Semicolon = other.Semicolon;
        Context = other.Context;
        Attributes = other.Attributes;
    }

    public FieldDefinition(Token identifier, TypeInstance type, ImmutableArray<Token> modifiers, ImmutableArray<AttributeDecorator> attributes)
    {
        Identifier = identifier;
        Type = type;
        Modifiers = modifiers;
        Attributes = attributes;
    }

    public override string ToString() => $"{(Modifiers.IsEmpty ? string.Empty : $"{string.Join(' ', Modifiers)} ")}{Type} {Identifier}";
}
