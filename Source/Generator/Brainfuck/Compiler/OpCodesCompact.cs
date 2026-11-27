namespace Vibrissa.Runtime.Brainfuck;

public enum OpCodesCompact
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
    Clear = 'C',
    Move = 'M',
}
