using Vibrissa.Compiler;
using Vibrissa.Parsing.AST;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing;

public class StructDefinition :
    INode,
    IDefinition,
    IExportable,
    IPositioned,
    ILocated,
    IIdentifiable<Token>,
    IHaveAttributes,
    ITemplateable
{
    public ImmutableArray<AttributeDecorator> Attributes { get; }
    public Token Identifier { get; }
    public Token BracketStart { get; }
    public Token BracketEnd { get; }
    public Uri File { get; }
    public ImmutableArray<FieldDefinition> Fields { get; }
    public ImmutableArray<Token> Modifiers { get; }
    public TemplateDecorator? Template { get; }
    public ParentAnnotation? ParentAnnotation { get; }
    public ImmutableArray<FunctionDefinition> Functions { get; }
    public ImmutableArray<GeneralFunctionDefinition> GeneralFunctions { get; }
    public ImmutableArray<FunctionDefinition> Operators { get; }

    public bool IsExported => Modifiers.Contains(ProtectionKeywords.Export);
    public virtual Position Position => new Position(Identifier, BracketStart, BracketEnd).Union(Attributes);
    public Location Location => new(Position, File);

    AttributeScope IHaveAttributes.AttributeUsageKind => AttributeScope.Struct;

    public StructDefinition(StructDefinition other)
    {
        Attributes = other.Attributes;
        Identifier = other.Identifier;
        BracketStart = other.BracketStart;
        BracketEnd = other.BracketEnd;
        File = other.File;
        Fields = other.Fields;
        Modifiers = other.Modifiers;
        Template = other.Template;
        ParentAnnotation = other.ParentAnnotation;
        Functions = other.Functions;
        GeneralFunctions = other.GeneralFunctions;
        Operators = other.Operators;
    }

    public StructDefinition(
        Token name,
        Token bracketStart,
        Token bracketEnd,
        ImmutableArray<AttributeDecorator> attributes,
        ImmutableArray<Token> modifiers,
        TemplateDecorator? template,
        ParentAnnotation? parentAnnotation,
        ImmutableArray<FieldDefinition> fields,
        ImmutableArray<FunctionDefinition> methods,
        ImmutableArray<GeneralFunctionDefinition> generalMethods,
        ImmutableArray<FunctionDefinition> operators,
        Uri file)
    {
        foreach (FunctionDefinition method in methods) method.Context = this;
        foreach (GeneralFunctionDefinition generalMethod in generalMethods) generalMethod.Context = this;
        foreach (FunctionDefinition @operator in operators) @operator.Context = this;
        foreach (FieldDefinition field in fields) field.Context = this;

        Identifier = name;
        BracketStart = bracketStart;
        BracketEnd = bracketEnd;
        Fields = fields;
        Functions = methods;
        GeneralFunctions = generalMethods;
        Attributes = attributes;
        Operators = operators;
        Modifiers = modifiers;
        Template = template;
        ParentAnnotation = parentAnnotation;

        File = file;
    }

    public override string ToString() => $"struct {Identifier.Content}";
}
