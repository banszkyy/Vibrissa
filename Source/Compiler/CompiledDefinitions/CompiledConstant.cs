using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledVariableConstant :
    IHaveCompiledType,
    IIdentifiable<string>,
    IInFile,
    ILocated,
    ICompiledNode,
    ICompiledDefinition<VariableDefinition>,
    IReferenceable<IdentifierExpression>
{
    public VariableDefinition Definition { get; }
    public CompiledValue Value { get; }
    public GeneralType Type { get; }

    public string Identifier => Definition.Identifier.Content;
    public Uri File => Definition.File;
    public Location Location => Definition.Location;

    public List<Reference<IdentifierExpression>> References { get; }

    public CompiledVariableConstant(CompiledValue value, GeneralType type, VariableDefinition definition)
    {
        Definition = definition;
        Value = value;
        Type = type;
        References = new();
    }
}
