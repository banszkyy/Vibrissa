namespace Vibrissa.Compiler;

public class CompiledStackAllocation : CompiledExpression
{
    public required CompiledTypeExpression TypeExpression { get; init; }
    public required ImmutableArray<CompiledInitializationItem> Initialization { get; init; }

    public override string ToString() => $"new {Type}{(Initialization.IsDefaultOrEmpty ? null : $"{{{string.Join(", ", Initialization.Select(v => v.ToString()))}}}")}";
}
