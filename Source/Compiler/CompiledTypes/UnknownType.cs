using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class UnknownType : GeneralType,
    IEquatable<UnknownType>
{
    public static readonly UnknownType Instance = new();

    UnknownType()
    {
    }

    public override bool Equals(object? other) => Equals(other as UnknownType);
    public override bool Equals(GeneralType? other) => Equals(other as UnknownType);
    public bool Equals(UnknownType? other)
    {
        if (other is null) return false;
        return true;
    }

    public override bool Equals(TypeInstance? other) => false;
    public override string ToString() => "?";
    public override int GetHashCode() => throw new NotImplementedException();
}
