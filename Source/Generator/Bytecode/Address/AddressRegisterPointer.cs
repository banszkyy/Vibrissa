using Vibrissa.Runtime.Bytecode;

namespace Vibrissa.Compiler;

public class AddressRegisterPointer : Address
{
    public Register Register { get; }

    public AddressRegisterPointer(Register register)
    {
        Register = register;
    }

    [ExcludeFromCodeCoverage]
    public override string ToString() => $"{Register}";
}
