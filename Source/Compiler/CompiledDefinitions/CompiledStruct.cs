using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledStruct :
    IReferenceable<TypeInstance>,
    IIdentifiable<string>,
    IInFile,
    ILocated,
    ICompiledNode,
    IHaveAttributes,
    ICompiledDefinition<StructDefinition>
{
    public StructDefinition Definition { get; }
    public ImmutableArray<CompiledField> Fields { get; }
    public List<Reference<TypeInstance>> References { get; }
    public GeneralType? Parent { get; internal set; }

    public string Identifier => Definition.Identifier.Content;
    public Uri File => Definition.File;
    public Location Location => Definition.Location;
    AttributeScope IHaveAttributes.AttributeUsageKind => (Definition as IHaveAttributes).AttributeUsageKind;
    public ImmutableArray<AttributeDecorator> Attributes => Definition.Attributes;

    public CompiledStruct(ImmutableArray<CompiledField> fields, GeneralType? parent, StructDefinition definition)
    {
        Definition = definition;
        Fields = fields;
        Parent = parent;
        foreach (CompiledField field in fields) field.Context = this;

        References = new List<Reference<TypeInstance>>();
    }

    void GetFieldsRecursively(List<CompiledField> result)
    {
        if (Parent is not null)
        {
            if (!Parent.Is(out StructType? parentStructType)) throw new UnreachableException();
            parentStructType.Struct.GetFieldsRecursively(result);
        }
        result.AddRange(Fields);
    }

    public ImmutableArray<CompiledField> GetFieldsRecursively()
    {
        List<CompiledField> result = new();
        GetFieldsRecursively(result);
        return result.ToImmutableArray();
    }

    public override string ToString()
    {
        StringBuilder result = new();
        result.Append("struct ");

        result.Append(Identifier);

        if (Definition.Template is not null)
        {
            result.Append('<');
            result.AppendJoin(", ", Definition.Template.Parameters);
            result.Append('>');
        }

        if (Parent is not null)
        {
            result.Append(' ');
            result.Append(Parent.ToString());
        }

        return result.ToString();
    }
}
