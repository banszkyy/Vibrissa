using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class UnresolvedTemplateType : GeneralType,
    IEquatable<UnresolvedTemplateType>,
    IReferenceableTo<TemplateParameterDefinition>
{
    public string Identifier => Definition.Identifier.Content;
    public TemplateParameterDefinition Definition { get; }
    public Uri File { get; }

    TemplateParameterDefinition? IReferenceableTo<TemplateParameterDefinition>.Reference
    {
        get => Definition;
        set => throw new InvalidOperationException();
    }

    public UnresolvedTemplateType(TemplateParameterDefinition definition, Uri originalFile)
    {
        Definition = definition;
        File = originalFile;
    }

    public override bool Equals(object? other) => Equals(other as UnresolvedTemplateType);
    public override bool Equals(GeneralType? other) => Equals(other as UnresolvedTemplateType);
    public bool Equals(UnresolvedTemplateType? other)
    {
        if (other is null) return false;
        if (!Identifier.Equals(other.Identifier)) return false;
        return true;
    }
    public override bool Equals(TypeInstance? other)
    {
        if (other is null) return false;

        if (other is not TypeInstanceSimple otherSimple)
        { return false; }

        if (TypeKeywords.List.Contains(otherSimple.Identifier.Content))
        { return false; }

        return false;
    }
    public override int GetHashCode() => HashCode.Combine(Identifier);
    public override string ToString() => Identifier;
}
