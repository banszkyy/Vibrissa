using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class GeneralFunctionDefinition : FunctionThingDefinition,
    IInContext<StructDefinition>
{
    /// <summary>
    /// Set by the <see cref="StructDefinition"/>
    /// </summary>
    [NotNull] public StructDefinition? Context { get; set; }
    public override ImmutableArray<AttributeDecorator> Attributes { get; }

    public override bool IsTemplate => Template is not null || Context.Template is not null;

    public GeneralFunctionDefinition(GeneralFunctionDefinition other) : base(other)
    {
        Context = other.Context;
        Attributes = other.Attributes;
    }

    public GeneralFunctionDefinition(
        Token identifier,
        ImmutableArray<Token> modifiers,
        ParameterDefinitionCollection parameters,
        AST.Block? block,
        Uri file)
        : base(modifiers, identifier, parameters, null, block, file)
    {
        Attributes = ImmutableArray<AttributeDecorator>.Empty;
    }

    public override string ToString()
    {
        StringBuilder result = new();
        if (IsExported)
        { result.Append("export "); }
        result.Append(Identifier.Content);

        result.Append('(');
        if (Parameters.Length > 0)
        {
            for (int i = 0; i < Parameters.Length; i++)
            {
                if (i > 0) result.Append(", ");
                result.Append(Parameters[i].Type);
            }
        }
        result.Append(')');

        result.Append(Block?.ToString() ?? ";");

        return result.ToString();
    }

    public override string ToReadable(IReadOnlyDictionary<string, CompiledTemplateArgument>? templateArguments = null)
    {
        StringBuilder result = new();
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
