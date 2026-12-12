using Vibrissa.Parsing.AST;
using Vibrissa.Tokens;

namespace Vibrissa.Compiler;

public delegate bool ComputeValue(Expression value, out CompiledValue computedValue);
public delegate bool FindType(Token token, Uri relevantFile, [NotNullWhen(true)] out GeneralType? computedValue, [NotNullWhen(false)] out PossibleDiagnostic? error);

public static class TypeExtensions
{
    public static bool TryGetNumericType(this GeneralType type, out NumericType numericType)
    {
        numericType = default;
        return type.FinalValue switch
        {
            PrimitiveType v => v.TryGetNumericType(out numericType),
            PointerType v => v.TryGetNumericType(out numericType),
            _ => false,
        };
    }

    public static bool TryGetNumericType(this PrimitiveType type, out NumericType numericType)
    {
        numericType = default;
        switch (type.Type)
        {
            case PrimitiveTypeKind.U8:
            case PrimitiveTypeKind.U16:
            case PrimitiveTypeKind.U32:
            case PrimitiveTypeKind.U64:
                numericType = NumericType.UnsignedInteger;
                return true;
            case PrimitiveTypeKind.I8:
            case PrimitiveTypeKind.I16:
            case PrimitiveTypeKind.I32:
            case PrimitiveTypeKind.I64:
                numericType = NumericType.SignedInteger;
                return true;
            case PrimitiveTypeKind.F32:
                numericType = NumericType.Float;
                return true;
            default:
                throw new UnreachableException(type.Type.ToString());
        }
    }

    public static bool TryGetNumericType(this PointerType type, out NumericType numericType)
    {
        numericType = NumericType.SignedInteger;
        return true;
    }
}
