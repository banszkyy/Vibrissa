using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledAnyTypeExpression : CompiledTypeExpression,
    IEquatable<CompiledAnyTypeExpression>
{
    [SetsRequiredMembers]
    public CompiledAnyTypeExpression(Location location) : base(location)
    {

    }

    public override bool Equals(object? other) => Equals(other as CompiledAnyTypeExpression);
    public override bool Equals(CompiledTypeExpression? other) => Equals(other as CompiledAnyTypeExpression);
    public bool Equals(CompiledAnyTypeExpression? other)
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

    public static CompiledAnyTypeExpression CreateAnonymous(ILocated location) => new(location.Location);
}
