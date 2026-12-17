using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class TypeInstanceSimple : TypeInstance,
    IEquatable<TypeInstanceSimple?>,
    IReferenceableTo<object>
{
    /// <summary> Set by the compiler </summary>
    public GeneralType? CompiledType { get; set; }

    /// <summary> Set by the compiler </summary>
    public CompiledTypeExpression? CompiledTypeExpression { get; set; }

    public Token Identifier { get; }
    public TemplateArgumentListExpression? TemplateArguments { get; }
    public object? Reference { get; set; }

    public override Position Position => TemplateArguments is null
        ? Identifier.Position
        : new Position(Identifier).Union(TemplateArguments);

    public TypeInstanceSimple(Token identifier, Uri file) : base(file)
    {
        Identifier = identifier;
        TemplateArguments = null;
    }

    public TypeInstanceSimple(Token identifier, Uri file, TemplateArgumentListExpression templateArguments) : base(file)
    {
        Identifier = identifier;
        TemplateArguments = templateArguments;
    }

    public override bool Equals(object? obj) => obj is TypeInstanceSimple other && Equals(other);
    public override bool Equals(TypeInstance? other) => other is TypeInstanceSimple other_ && Equals(other_);
    public bool Equals(TypeInstanceSimple? other)
    {
        if (other is null) return false;
        if (Identifier.Content != other.Identifier.Content) return false;

        if (TemplateArguments is null) return other.TemplateArguments is null;
        if (other.TemplateArguments is null) return false;

        if (TemplateArguments.Arguments.Length != other.TemplateArguments.Arguments.Length) return false;
        for (int i = 0; i < TemplateArguments.Arguments.Length; i++)
        {
            if (!TemplateArguments.Arguments[i].Equals(other.TemplateArguments.Arguments[i]))
            { return false; }
        }
        return true;
    }

    public override int GetHashCode() => HashCode.Combine((byte)3, Identifier, TemplateArguments);

    public static TypeInstanceSimple CreateAnonymous(string name, Uri file)
        => new(new PhantomToken(name), file);

    public static TypeInstanceSimple CreateAnonymous(string name, Uri file, ImmutableArray<TemplateParameterDefinition>? templateArguments)
    {
        if (templateArguments == null)
        {
            return new TypeInstanceSimple(new PhantomToken(name), file);
        }
        else
        {
            TemplateArgumentExpression[] templateTypesConverted = new TemplateArgumentExpression[templateArguments.Value.Length];
            for (int i = 0; i < templateArguments.Value.Length; i++)
            {
                templateTypesConverted[i] = new TemplateArgumentExpressionType(CreateAnonymous(templateArguments.Value[i].Identifier.Content, file), file);
            }
            return new TypeInstanceSimple(new PhantomToken(name), file, new TemplateArgumentListExpression(templateTypesConverted.ToImmutableArray(), ImmutableArray<Token>.Empty, TokenPair.CreateAnonymous("<", ">"), file));
        }
    }

    public override string ToString()
    {
        if (TemplateArguments is null) return Identifier.Content;
        return $"{Identifier.Content}<{string.Join(", ", TemplateArguments)}>";
    }
    public override string ToString(IReadOnlyDictionary<string, CompiledTemplateArgument>? templateArguments)
    {
        string identifier = Identifier.Content;
        if (templateArguments is not null && templateArguments.TryGetValue(Identifier.Content, out CompiledTemplateArgument? replaced))
        { identifier = replaced.ToString(); }

        if (TemplateArguments is null)
        { return identifier; }

        StringBuilder result = new(identifier);
        result.Append('<');
        for (int i = 0; i < TemplateArguments.Arguments.Length; i++)
        {
            if (i > 0) result.Append(", ");
            result.Append(TemplateArguments.Arguments[i] switch
            {
                TemplateArgumentExpressionType v => v.Value.ToString(templateArguments),
                TemplateArgumentExpressionValue v => v.Value.ToString(),
                _ => throw new UnreachableException(),
            });
        }
        result.Append('>');
        return result.ToString();
    }
}
