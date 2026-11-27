using Vibrissa.Generators.Brainfuck;

namespace Vibrissa.Runtime.Brainfuck;

public readonly struct CompactCodeSegment
{
    public OpCodesCompact OpCode { get; }

    public int Count { get; init; }
    public sbyte Arg1 { get; init; }
    public sbyte Arg2 { get; init; }
    public sbyte Arg3 { get; init; }
    public sbyte Arg4 { get; init; }

    public CompactCodeSegment(OpCodesCompact opCode)
    {
        OpCode = opCode;
        Count = 1;
    }

    public CompactCodeSegment(char opCode)
    {
        OpCode = (OpCodesCompact)CompactCode.ToOpCode(opCode);
        Count = 1;
    }

    public override string ToString()
    {
        StringBuilder result = new();

        switch (OpCode)
        {
            case OpCodesCompact.PointerRight:
                result.Append('>');
                break;
            case OpCodesCompact.PointerLeft:
                result.Append('<');
                break;
            case OpCodesCompact.Add:
                result.Append('+');
                break;
            case OpCodesCompact.Sub:
                result.Append('-');
                break;
            case OpCodesCompact.BranchStart:
                result.Append('[');
                break;
            case OpCodesCompact.BranchEnd:
                result.Append(']');
                break;
            case OpCodesCompact.Out:
                result.Append('.');
                break;
            case OpCodesCompact.In:
                result.Append(',');
                break;
            case OpCodesCompact.Clear:
                result.Append("[-]");
                break;
            case OpCodesCompact.Move:
                result.Append('(');
                result.Append('M');

                if (Arg1 != 0) result.Append($"{Arg1};");
                if (Arg2 != 0) result.Append($"{Arg2};");
                if (Arg3 != 0) result.Append($"{Arg3};");
                if (Arg4 != 0) result.Append($"{Arg4};");

                result.Append(')');
                break;
            default:
                result.Append("NULL");
                break;
        }
        if (Count > 1) result.Append(Count);

        return result.ToString();
    }
}
