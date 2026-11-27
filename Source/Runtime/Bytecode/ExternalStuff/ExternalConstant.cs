using Vibrissa.Compiler;

namespace Vibrissa.Runtime.Bytecode;

public class ExternalConstant
{
    public string Name;
    public CompiledValue Value;

    public ExternalConstant(string name, CompiledValue value)
    {
        Name = name;
        Value = value;
    }
}
