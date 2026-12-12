using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledVoidTypeExpression : CompiledTypeExpression,
    IEquatable<CompiledVoidTypeExpression>
{
    [SetsRequiredMembers]
    public CompiledVoidTypeExpression(Location location) : base(location)
    {

    }

    public override bool Equals(object? other) => Equals(other as CompiledVoidTypeExpression);
    public override bool Equals(CompiledTypeExpression? other) => Equals(other as CompiledVoidTypeExpression);
    public bool Equals(CompiledVoidTypeExpression? other)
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

    public static CompiledVoidTypeExpression CreateAnonymous(ILocated location) => new(location.Location);
}
