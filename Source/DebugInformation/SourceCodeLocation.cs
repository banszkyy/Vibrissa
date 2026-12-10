namespace Vibrissa.Runtime.Debug;

[ExcludeFromCodeCoverage]
public struct SourceCodeLocation : IEquatable<SourceCodeLocation>
{
    public MutableRange<int> Instructions;
    public Location Location;
    public bool IsSubtle;

    public readonly bool Contains(int instruction) =>
        Instructions.Start <= instruction &&
        Instructions.End > instruction;

    public override readonly string ToString() => $"({Instructions} -> {Location.Position})";

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is SourceCodeLocation other && Equals(other);
    public bool Equals(SourceCodeLocation other) => Instructions.Equals(other.Instructions)
            && Location.Equals(other.Location)
            && IsSubtle == other.IsSubtle;
    public override readonly int GetHashCode() => Instructions.GetHashCode();

    public static bool operator ==(SourceCodeLocation left, SourceCodeLocation right) => left.Equals(right);
    public static bool operator !=(SourceCodeLocation left, SourceCodeLocation right) => !left.Equals(right);
}
