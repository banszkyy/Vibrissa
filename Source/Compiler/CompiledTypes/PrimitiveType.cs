using Vibrissa.Runtime.Bytecode;
using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public enum PrimitiveTypeKind : byte
{
    U8,
    I8,
    U16,
    I16,
    U32,
    I32,
    U64,
    I64,
    F32,
}

public static class PrimitiveTypeExtensions
{
    public static bool IsSigned(this PrimitiveTypeKind type) => type is PrimitiveTypeKind.I8 or PrimitiveTypeKind.I16 or PrimitiveTypeKind.I32 or PrimitiveTypeKind.I64;
    public static bool IsUnsigned(this PrimitiveTypeKind type) => type is PrimitiveTypeKind.U8 or PrimitiveTypeKind.U16 or PrimitiveTypeKind.U32 or PrimitiveTypeKind.U64;
    public static bool IsFloat(this PrimitiveTypeKind type) => type is PrimitiveTypeKind.F32;
    public static bool IsInteger(this PrimitiveTypeKind type) => type is PrimitiveTypeKind.U8 or PrimitiveTypeKind.I8 or PrimitiveTypeKind.U16 or PrimitiveTypeKind.I16 or PrimitiveTypeKind.U32 or PrimitiveTypeKind.I32 or PrimitiveTypeKind.U64 or PrimitiveTypeKind.I64;
}

public class PrimitiveType : GeneralType,
    IEquatable<PrimitiveType>
{
    public static readonly PrimitiveType U8 = new(PrimitiveTypeKind.U8);
    public static readonly PrimitiveType I8 = new(PrimitiveTypeKind.I8);
    public static readonly PrimitiveType Char = new(PrimitiveTypeKind.U16);
    public static readonly PrimitiveType I16 = new(PrimitiveTypeKind.I16);
    public static readonly PrimitiveType U32 = new(PrimitiveTypeKind.U32);
    public static readonly PrimitiveType I32 = new(PrimitiveTypeKind.I32);
    public static readonly PrimitiveType U64 = new(PrimitiveTypeKind.U64);
    public static readonly PrimitiveType I64 = new(PrimitiveTypeKind.I64);
    public static readonly PrimitiveType F32 = new(PrimitiveTypeKind.F32);

    public PrimitiveTypeKind Type { get; }

    public RuntimeType RuntimeType => Type switch
    {
        PrimitiveTypeKind.U8 => RuntimeType.U8,
        PrimitiveTypeKind.I8 => RuntimeType.I8,
        PrimitiveTypeKind.U16 => RuntimeType.U16,
        PrimitiveTypeKind.I16 => RuntimeType.I16,
        PrimitiveTypeKind.U32 => RuntimeType.U32,
        PrimitiveTypeKind.I32 => RuntimeType.I32,
        PrimitiveTypeKind.U64 => throw new NotImplementedException(Type.ToString()),
        PrimitiveTypeKind.I64 => throw new NotImplementedException(Type.ToString()),
        PrimitiveTypeKind.F32 => RuntimeType.F32,
        _ => throw new UnreachableException(Type.ToString()),
    };

    public PrimitiveType(PrimitiveTypeKind type)
    {
        Type = type;
    }

    public static PrimitiveType CreateNumeric(NumericType type, BitWidth size) => type switch
    {
        NumericType.UnsignedInteger => size switch
        {
            BitWidth._8 => U8,
            BitWidth._16 => Char,
            BitWidth._32 => U32,
            BitWidth._64 => U64,
            _ => throw new UnreachableException(),
        },
        NumericType.SignedInteger => size switch
        {
            BitWidth._8 => I8,
            BitWidth._16 => I16,
            BitWidth._32 => I32,
            BitWidth._64 => I64,
            _ => throw new UnreachableException(),
        },
        NumericType.Float => size switch
        {
            BitWidth._8 => throw new NotImplementedException(),
            BitWidth._16 => throw new NotImplementedException(),
            BitWidth._32 => F32,
            BitWidth._64 => throw new NotImplementedException(),
            _ => throw new UnreachableException(),
        },
        _ => throw new UnreachableException(),
    };

    public override bool Equals(object? other) => Equals(other as PrimitiveType);
    public override bool Equals(GeneralType? other) => Equals(other as PrimitiveType);
    public bool Equals(PrimitiveType? other)
    {
        if (other is null) return false;
        if (Type != other.Type) return false;
        return true;
    }
    public override bool Equals(TypeInstance? other)
    {
        if (other is null) return false;

        if (other is not TypeInstanceSimple otherSimple)
        { return false; }

        if (TypeKeywords.PrimitiveTypes.TryGetValue(otherSimple.Identifier.Content, out PrimitiveTypeKind type))
        { return Type == type; }

        return false;
    }
    public override int GetHashCode() => HashCode.Combine(Type);
    public override string ToString() => Type switch
    {
        PrimitiveTypeKind.U8 => TypeKeywords.U8,
        PrimitiveTypeKind.I8 => TypeKeywords.I8,
        PrimitiveTypeKind.U16 => TypeKeywords.U16,
        PrimitiveTypeKind.I16 => TypeKeywords.I16,
        PrimitiveTypeKind.U32 => TypeKeywords.U32,
        PrimitiveTypeKind.I32 => TypeKeywords.I32,
        PrimitiveTypeKind.U64 => TypeKeywords.U64,
        PrimitiveTypeKind.I64 => TypeKeywords.I64,
        PrimitiveTypeKind.F32 => TypeKeywords.F32,
        _ => throw new UnreachableException(),
    };

    public static PrimitiveType Create(RuntimeType type) => type switch
    {
        RuntimeType.Null => throw new UnreachableException(),
        RuntimeType.U8 => U8,
        RuntimeType.I8 => I8,
        RuntimeType.U16 => Char,
        RuntimeType.I16 => I16,
        RuntimeType.U32 => U32,
        RuntimeType.I32 => I32,
        RuntimeType.F32 => F32,
        _ => throw new UnreachableException(),
    };
}
