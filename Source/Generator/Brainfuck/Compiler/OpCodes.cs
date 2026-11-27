namespace Vibrissa.Runtime.Brainfuck;

public enum OpCodes
{
    NULL = '\0',
    PointerRight = '>',
    PointerLeft = '<',
    Add = '+',
    Sub = '-',
    BranchStart = '[',
    BranchEnd = ']',
    Out = '.',
    In = ',',
    Break = '$',
}
