using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class AnyType : GeneralType,
    IEquatable<AnyType>
{
    public static readonly AnyType Any = new();

    AnyType()
    {
    }

    public override bool Equals(object? other) => Equals(other as AnyType);
    public override bool Equals(GeneralType? other) => Equals(other as AnyType);
    public bool Equals(AnyType? other)
    {
        if (other is null) return false;
        return true;
    }
    public override bool Equals(TypeInstance? other)
    {
        if (other is null) return false;

        if (other is not TypeInstanceSimple otherSimple)
        { return false; }

        if (otherSimple.Identifier.Content == TypeKeywords.Any)
        { return true; }

        return false;
    }
    public override int GetHashCode() => base.GetHashCode();
    public override string ToString() => TypeKeywords.Any;
}
