using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Tokens;

namespace Vibrissa.Compiler;

public class CompiledUnresolvedTemplateTypeExpression : CompiledTypeExpression,
    IEquatable<CompiledUnresolvedTemplateTypeExpression>,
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

    [SetsRequiredMembers]
    public CompiledUnresolvedTemplateTypeExpression(TemplateParameterDefinition definition, Uri originalFile, Location location) : base(location)
    {
        Definition = definition;
        File = originalFile;
    }

    public override bool Equals(object? other) => Equals(other as CompiledUnresolvedTemplateTypeExpression);
    public override bool Equals(CompiledTypeExpression? other) => Equals(other as CompiledUnresolvedTemplateTypeExpression);
    public bool Equals(CompiledUnresolvedTemplateTypeExpression? other)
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

    public static CompiledUnresolvedTemplateTypeExpression CreateAnonymous(UnresolvedTemplateType type, ILocated location) => new(
        new TemplateParameterDefinition(new PhantomToken(type.Identifier), ImmutableArray<TypeInstance>.Empty, type.File),
        type.File,
        location.Location
    );
}
