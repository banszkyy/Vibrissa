using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public abstract class CompiledTemplateArgument
{
    public required TemplateParameterDefinition? Definition { get; init; }

    public abstract bool SameAs(CompiledTemplateArgument other);
    public abstract override string ToString();
}
