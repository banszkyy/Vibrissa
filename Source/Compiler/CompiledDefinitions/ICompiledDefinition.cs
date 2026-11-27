namespace Vibrissa.Compiler;

public interface ICompiledDefinition<TDefinition>
{
    TDefinition Definition { get; }
}
