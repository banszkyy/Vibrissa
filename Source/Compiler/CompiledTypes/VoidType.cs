using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class VoidType : GeneralType,
    IEquatable<VoidType>
{
    public static readonly VoidType Void = new();

    VoidType()
    {
    }

    public override bool Equals(object? other) => Equals(other as VoidType);
    public override bool Equals(GeneralType? other) => Equals(other as VoidType);
    public bool Equals(VoidType? other)
    {
        if (other is null) return false;
        return true;
    }
    public override bool Equals(TypeInstance? other)
    {
        if (other is null) return false;

        if (other is not TypeInstanceSimple otherSimple)
        { return false; }

        if (otherSimple.Identifier.Content == TypeKeywords.Void)
        { return true; }

        return false;
    }
    public override int GetHashCode() => base.GetHashCode();
    public override string ToString() => TypeKeywords.Void;
}
