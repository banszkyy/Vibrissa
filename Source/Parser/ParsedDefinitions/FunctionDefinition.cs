using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class FunctionDefinition : FunctionThingDefinition,
    IHaveType,
    IInContext<StructDefinition?>,
    IHaveAttributes
{
    /// <summary>
    /// Set by the <see cref="StructDefinition"/>
    /// </summary>
    public StructDefinition? Context { get; set; }

    public override ImmutableArray<AttributeDecorator> Attributes { get; }
    public TypeInstance Type { get; }

    public override Position Position => base.Position.Union(Type);

    public string? ExternalFunctionName => Attributes.TryGetAttribute(AttributeConstants.ExternalIdentifier, out AttributeDecorator? attribute) && attribute.TryGetValue(out string? name) ? name : null;

    [MemberNotNullWhen(true, nameof(BuiltinFunctionName))]
    public bool IsBuiltin => Attributes.TryGetAttribute(AttributeConstants.BuiltinIdentifier, out _);
    public string? BuiltinFunctionName => Attributes.TryGetAttribute(AttributeConstants.BuiltinIdentifier, out AttributeDecorator? attribute) && attribute.TryGetValue(out string? name) ? name : null;

    public string? ExposedFunctionName =>
        Attributes.TryGetAttribute(AttributeConstants.ExposeIdentifier, out AttributeDecorator? attribute)
            ? attribute.TryGetValue(out string? name) ? name : Identifier.Content
            : null;

    public override bool IsTemplate => Template is not null || Context?.Template is not null;

    public FunctionDefinition(FunctionDefinition other) : base(other)
    {
        Attributes = other.Attributes;
        Type = other.Type;
        Context = other.Context;
    }

    public FunctionDefinition(
        ImmutableArray<AttributeDecorator> attributes,
        ImmutableArray<Token> modifiers,
        TypeInstance type,
        Token identifier,
        ParameterDefinitionCollection parameters,
        TemplateDecorator? templateInfo,
        AST.Block? block,
        Uri file)
        : base(modifiers, identifier, parameters, templateInfo, block, file)
    {
        Attributes = attributes;
        Type = type;
    }

    public override string ToString()
    {
        StringBuilder result = new();
        if (IsExported)
        { result.Append("export "); }

        result.Append(Type.ToString());
        result.Append(' ');

        result.Append(Identifier.Content);

        result.Append('(');
        if (Parameters.Length > 0)
        {
            for (int i = 0; i < Parameters.Length; i++)
            {
                if (i > 0) result.Append(", ");
                result.Append(Parameters[i].Type.ToString());
            }
        }
        result.Append(')');

        result.Append(Block?.ToString() ?? ";");

        return result.ToString();
    }

    public override string ToReadable(IReadOnlyDictionary<string, CompiledTemplateArgument>? templateArguments = null)
    {
        StringBuilder result = new();
        result.Append(Type.ToString(templateArguments));
        result.Append(' ');
        result.Append(Identifier.ToString());
        result.Append('(');
        for (int i = 0; i < Parameters.Length; i++)
        {
            if (i > 0) result.Append(", ");
            result.Append(Parameters[i].Type.ToString(templateArguments));
            result.Append(Parameters[i].SpreadOperator);
        }
        result.Append(')');
        return result.ToString();
    }
}
