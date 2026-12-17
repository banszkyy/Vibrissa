using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledStructTypeExpression : CompiledTypeExpression,
    IEquatable<CompiledStructTypeExpression>,
    IReferenceableTo<CompiledStruct>
{
    public CompiledStruct Struct { get; }
    public ImmutableDictionary<string, CompiledTemplateArgument> TemplateArguments { get; }
    public Uri File { get; }

    CompiledStruct? IReferenceableTo<CompiledStruct>.Reference
    {
        get => Struct;
        set => throw new InvalidOperationException();
    }

    [SetsRequiredMembers]
    public CompiledStructTypeExpression(CompiledStructTypeExpression other) : base(other.Location)
    {
        Struct = other.Struct;
        TemplateArguments = other.TemplateArguments;
        File = other.File;
    }

    [SetsRequiredMembers]
    public CompiledStructTypeExpression(CompiledStruct @struct, Uri originalFile, Location location) : base(location)
    {
        Struct = @struct;
        if (@struct.Definition.Template is not null)
        {
            TemplateArguments = @struct.Definition.Template.Parameters
                .Select(v => new KeyValuePair<string, CompiledTemplateArgument>(v.Identifier.Content, new CompiledTemplateArgumentType()
                {
                    Value = new UnresolvedTemplateType(v, originalFile),
                    Definition = v,
                }))
                .ToImmutableDictionary();
        }
        else
        { TemplateArguments = ImmutableDictionary<string, CompiledTemplateArgument>.Empty; }
        File = originalFile;
    }

    [SetsRequiredMembers]
    public CompiledStructTypeExpression(CompiledStruct @struct, Uri originalFile, IReadOnlyList<CompiledTemplateArgument> templateArguments, Location location) : base(location)
    {
        Struct = @struct;
        if (@struct.Definition.Template is not null)
        {
            Dictionary<string, CompiledTemplateArgument> result = new(@struct.Definition.Template.Parameters.Length);

            if (@struct.Definition.Template.Parameters.Length != templateArguments.Count)
            { throw new InternalExceptionWithoutContext($"Wrong number of template arguments defined: expected {@struct.Definition.Template.Parameters.Length} passed {templateArguments.Count}"); }

            for (int i = 0; i < @struct.Definition.Template.Parameters.Length; i++)
            { result.Add(@struct.Definition.Template.Parameters[i].Identifier.Content, templateArguments[i]); }

            TemplateArguments = result.ToImmutableDictionary();
        }
        else
        { TemplateArguments = ImmutableDictionary<string, CompiledTemplateArgument>.Empty; }
        File = originalFile;
    }

    [SetsRequiredMembers]
    public CompiledStructTypeExpression(CompiledStruct @struct, Uri originalFile, ImmutableDictionary<string, CompiledTemplateArgument> templateArguments, Location location) : base(location)
    {
        Struct = @struct;
        TemplateArguments = templateArguments;
        File = originalFile;
    }

    public override bool Equals(object? other) => Equals(other as CompiledStructTypeExpression);
    public override bool Equals(CompiledTypeExpression? other) => Equals(other as CompiledStructTypeExpression);
    public bool Equals(CompiledStructTypeExpression? other)
    {
        if (other is null) return false;
        if (!Utils.ReferenceEquals(Struct, other.Struct)) return false;
        return true;
    }
    public override bool Equals(TypeInstance? other)
    {
        if (other is null) return false;

        if (other is not TypeInstanceSimple otherSimple)
        { return false; }

        if (TypeKeywords.List.Contains(otherSimple.Identifier.Content))
        { return false; }

        if (Struct.Identifier == otherSimple.Identifier.Content)
        { return true; }

        return false;
    }
    public override int GetHashCode() => HashCode.Combine(Struct);
    public override string ToString()
    {
        StringBuilder result = new();
        result.Append(Struct.Identifier);

        if (!TemplateArguments.IsEmpty)
        { result.Append($"<{string.Join(", ", TemplateArguments.Values)}>"); }
        else if (Struct.Definition.Template is not null)
        { result.Append($"<{string.Join(", ", Struct.Definition.Template.Parameters)}>"); }

        return result.ToString();
    }
    public static CompiledStructTypeExpression CreateAnonymous(StructType type, ILocated location) => new(
        type.Struct,
        type.File,
        type.TemplateArguments,
        location.Location
    );
}
