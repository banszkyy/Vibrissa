using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public abstract class FunctionThingDefinition :
    INode,
    IExportable,
    IPositioned,
    IReadable,
    IIdentifiable<Token>,
    ILocated,
    IHaveAttributes,
    ICallableDefinition,
    ITemplateable
{
    public ImmutableArray<Token> Modifiers { get; }
    public Token Identifier { get; }
    public ParameterDefinitionCollection Parameters { get; }
    public AST.Block? Block { get; }
    public TemplateDecorator? Template { get; }
    public Uri File { get; }
    public abstract ImmutableArray<AttributeDecorator> Attributes { get; }

    public Location Location => new(Position, File);
    /// <summary>
    /// The first parameter is labeled as "this"
    /// </summary>
    public bool IsExtension => (Parameters.Length > 0) && Parameters[0].Modifiers.Contains(ModifierKeywords.This);
    public int ParameterCount => Parameters.Length;
    public bool IsExported => Modifiers.Contains(ProtectionKeywords.Export);
    public bool IsInline => Modifiers.Contains(ModifierKeywords.Inline);
    public virtual bool IsTemplate => Template is not null;

    AttributeScope IHaveAttributes.AttributeUsageKind => AttributeScope.Function;

    public virtual Position Position =>
        new Position(Identifier)
        .Union(Parameters.Position)
        .Union(Block)
        .Union(Modifiers)
        .Union(Attributes);

    protected FunctionThingDefinition(FunctionThingDefinition other)
    {
        Modifiers = other.Modifiers;
        Identifier = other.Identifier;
        Parameters = other.Parameters;
        Block = other.Block;
        Template = other.Template;
        File = other.File;
    }

    protected FunctionThingDefinition(
        ImmutableArray<Token> modifiers,
        Token identifier,
        ParameterDefinitionCollection parameters,
        TemplateDecorator? template,
        AST.Block? block,
        Uri file)
    {
        Modifiers = modifiers;
        Identifier = identifier;
        Parameters = parameters;
        Template = template;
        Block = block;
        File = file;
    }

    string IReadable.ToReadable() => ToReadable();
    public abstract string ToReadable(IReadOnlyDictionary<string, CompiledTemplateArgument>? templateArguments = null);
}
