namespace Vibrissa.Compiler;

[Flags]
public enum AttributeScope
{
    Function = 0x1,
    Struct = 0x2,
    Field = 0x4,
    TypeAlias = 0x8,
    Variable = 0x10,
    Enum = 0x20,
    Label = 0x40,

    TypeDefinition = Struct | TypeAlias | Enum,
}
