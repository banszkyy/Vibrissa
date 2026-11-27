namespace Vibrissa.Generators.Assembly;

[ExcludeFromCodeCoverage]
public class TextSectionBuilder : SectionBuilder
{
    public readonly HashSet<string> Imports;

    public TextSectionBuilder() : base()
    {
        Imports = new HashSet<string>();
    }

    public void AppendLabel(string label)
    {
        AppendText(' ', Indent);
        AppendTextLine($"{label}:");
    }

    public static string StringifyInstruction(Runtime.Bytecode.Opcode instruction) => (instruction switch
    {
        Runtime.Bytecode.Opcode.Move => "mov",
        Runtime.Bytecode.Opcode.Push => "push",
        Runtime.Bytecode.Opcode.PopTo8 => "pop",
        Runtime.Bytecode.Opcode.PopTo16 => "pop",
        Runtime.Bytecode.Opcode.PopTo32 => "pop",
        Runtime.Bytecode.Opcode.PopTo64 => "pop",

        Runtime.Bytecode.Opcode.MathAdd => "add",
        Runtime.Bytecode.Opcode.MathSub => "sub",
        Runtime.Bytecode.Opcode.Compare => "cmp",
        Runtime.Bytecode.Opcode.CompareF => "cmp",
        Runtime.Bytecode.Opcode.MathMultS => "imul",
        Runtime.Bytecode.Opcode.MathDivS => "idiv",
        Runtime.Bytecode.Opcode.MathMultU => "mul",
        Runtime.Bytecode.Opcode.MathDivU => "div",
        Runtime.Bytecode.Opcode.BitsAND => "and",
        Runtime.Bytecode.Opcode.BitsXOR => "xor",
        Runtime.Bytecode.Opcode.BitsOR => "or",
        Runtime.Bytecode.Opcode.BitsShiftRight => "shr",
        Runtime.Bytecode.Opcode.BitsShiftLeft => "shl",
        Runtime.Bytecode.Opcode.LogicOR => "or",
        Runtime.Bytecode.Opcode.LogicAND => "and",
        Runtime.Bytecode.Opcode.BitsNOT => "not",

        Runtime.Bytecode.Opcode.MathModS => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.MathModU => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.FMathAdd => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.FMathSub => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.FMathMult => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.FMathDiv => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.FMathMod => throw new NotImplementedException(),

        Runtime.Bytecode.Opcode.Call => "call",
        Runtime.Bytecode.Opcode.Return => "ret",
        Runtime.Bytecode.Opcode.Exit => "hlt",
        Runtime.Bytecode.Opcode.CallExternal => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.Crash => throw new NotImplementedException(),

        Runtime.Bytecode.Opcode.Jump => "jmp",
        Runtime.Bytecode.Opcode.JumpIfEqual => "je",
        Runtime.Bytecode.Opcode.JumpIfNotEqual => "jne",
        Runtime.Bytecode.Opcode.JumpIfGreaterOrEqualS => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfGreaterS => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfLessOrEqualS => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfLessS => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfGreaterOrEqualU => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfGreaterU => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfLessOrEqualU => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.JumpIfLessU => throw new NotImplementedException(),

        Runtime.Bytecode.Opcode.NOP => "nop",

        Runtime.Bytecode.Opcode.FTo => throw new NotImplementedException(),
        Runtime.Bytecode.Opcode.FFrom => throw new NotImplementedException(),

        _ => throw new UnreachableException(),
    }).ToUpperInvariant();

    void AppendInstructionNoEOL(string keyword)
    {
        AppendText(' ', Indent);
        AppendText(keyword);
    }

    public void AppendInstruction(string keyword)
    {
        AppendInstructionNoEOL(keyword);
        AppendText(Environment.NewLine);
    }

    public void AppendInstructionNoEOL(string keyword, params string[] operands)
    {
        AppendInstructionNoEOL(keyword);
        if (operands.Length > 0)
        {
            AppendText(' ');
            for (int i = 0; i < operands.Length; i++)
            {
                string operand = operands[i];
                if (i > 0)
                { AppendText(", "); }
                AppendText(operand);
            }
        }
    }

    public void AppendInstruction(string keyword, params string[] operands)
    {
        AppendInstructionNoEOL(keyword, operands);
        AppendText(Environment.NewLine);
    }
}
