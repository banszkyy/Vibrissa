using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class TemplateParameterDefinition :
    IPositioned,
    IInFile,
    IDefinition,
    ILocated,
    IIdentifiable<Token>,
    INode
{
    public Token Identifier { get; }
    public ImmutableArray<TypeInstance> Restrictions { get; }
    public Uri File { get; }

    public Position Position => Identifier.Position;
    public Location Location => new(Position, File);

    public TemplateParameterDefinition(Token identifier, ImmutableArray<TypeInstance> restrictions, Uri file)
    {
        Identifier = identifier;
        Restrictions = restrictions;
        File = file;
    }

    public override string ToString() => $"{Identifier}";
}
