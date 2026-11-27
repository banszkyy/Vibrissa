using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledUnknownTypeExpression : CompiledTypeExpression,
    IEquatable<CompiledUnknownTypeExpression>
{
    public string? Text { get; }

    [SetsRequiredMembers]
    public CompiledUnknownTypeExpression(string? text, Location location) : base(location)
    {
        Text = text;
    }

    public override bool Equals(object? other) => Equals(other as CompiledUnknownTypeExpression);
    public override bool Equals(CompiledTypeExpression? other) => Equals(other as CompiledUnknownTypeExpression);
    public bool Equals(CompiledUnknownTypeExpression? other)
    {
        if (other is null) return false;
        return true;
    }
    public override bool Equals(TypeInstance? other) => false;
    public override int GetHashCode() => base.GetHashCode();
    public override string ToString() => Text ?? "?";

    public static CompiledUnknownTypeExpression CreateAnonymous(UnknownType type, ILocated location) => new(null, location.Location);
}
