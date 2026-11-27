namespace Vibrissa.Compiler;

public class BuiltinFunction
{
    public Predicate<GeneralType> Type { get; }
    public ImmutableArray<Predicate<GeneralType>> Parameters { get; }

    public BuiltinFunction(Predicate<GeneralType> type)
    {
        Type = type;
        Parameters = ImmutableArray<Predicate<GeneralType>>.Empty;
    }

    public BuiltinFunction(Predicate<GeneralType> type, params Predicate<GeneralType>[] parameters) : this(type, parameters.ToImmutableArray()) { }

    public BuiltinFunction(Predicate<GeneralType> type, ImmutableArray<Predicate<GeneralType>> parameters)
    {
        Type = type;
        Parameters = parameters;
    }
}
