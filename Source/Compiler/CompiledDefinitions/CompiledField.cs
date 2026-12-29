using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledField :
    IHaveCompiledType,
    IInContext<CompiledStruct>,
    IIdentifiable<string>,
    IInFile,
    ILocated,
    ICompiledNode,
    IReferenceable<Expression>,
    IHaveAttributes,
    ICompiledDefinition<FieldDefinition>
{
    public FieldDefinition Definition { get; }
    public CompiledStruct Context { get; set; }
    public GeneralType Type { get; }

    public List<Reference<Expression>> References { get; } = new();

    public string Identifier => Definition.Identifier.Content;
    public Uri File => Context.File;
    public Location Location => Definition.Location;
    AttributeScope IHaveAttributes.AttributeUsageKind => (Definition as IHaveAttributes).AttributeUsageKind;
    public ImmutableArray<AttributeDecorator> Attributes => Definition.Attributes;

    public CompiledField(GeneralType type, CompiledStruct context, FieldDefinition definition)
    {
        Definition = definition;
        Type = type;
        Context = context;
    }

    public override string ToString() => $"{Type} {Identifier}";
}
