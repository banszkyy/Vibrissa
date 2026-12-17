using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledTemplateParameterAccess : CompiledConstantAccess
{
    public required TemplateParameterDefinition Parameter { get; init; }

    public override string ToString() => $"{Parameter.Identifier}";

    public override bool SameAs(CompiledConstantAccess other) => false; // TODO
}
