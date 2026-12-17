using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledLabelDeclaration : CompiledStatement,
    IReferenceable<IdentifierExpression>,
    IHaveInstructionOffset,
    IExposeable
{
    public static readonly FunctionType Type = new(VoidType.Void, ImmutableArray<GeneralType>.Empty, false);

    public required InstructionLabelDeclaration Definition { get; init; }
    public List<Reference<IdentifierExpression>> References { get; } = new();

    public string Identifier => Definition.Identifier.Content;

    public string? ExposedFunctionName =>
        Definition.Attributes.TryGetAttribute(AttributeConstants.ExposeIdentifier, out AttributeDecorator? attribute)
            ? attribute.TryGetValue(out string? name) ? name : Identifier
            : null;

    public override string ToString() => $"{Identifier}:";
}
