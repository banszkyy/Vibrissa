using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledPrimitiveTypeExpression : CompiledTypeExpression,
    IEquatable<CompiledPrimitiveTypeExpression>
{
    public PrimitiveTypeKind Type { get; }

    public RuntimeType RuntimeType => Type switch
    {
        PrimitiveTypeKind.U8 => RuntimeType.U8,
        PrimitiveTypeKind.I8 => RuntimeType.I8,
        PrimitiveTypeKind.U16 => RuntimeType.U16,
        PrimitiveTypeKind.I16 => RuntimeType.I16,
        PrimitiveTypeKind.U32 => RuntimeType.U32,
        PrimitiveTypeKind.I32 => RuntimeType.I32,
        PrimitiveTypeKind.F32 => RuntimeType.F32,

        _ => throw new UnreachableException(Type.ToString()),
    };

    [SetsRequiredMembers]
    public CompiledPrimitiveTypeExpression(PrimitiveTypeKind type, Location location) : base(location)
    {
        Type = type;
    }

    public override bool Equals(object? other) => Equals(other as CompiledPrimitiveTypeExpression);
    public override bool Equals(CompiledTypeExpression? other) => Equals(other as CompiledPrimitiveTypeExpression);
    public bool Equals(CompiledPrimitiveTypeExpression? other)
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

    public static CompiledPrimitiveTypeExpression CreateAnonymous(PrimitiveType type, ILocated location) => new(type.Type, location.Location);
}
