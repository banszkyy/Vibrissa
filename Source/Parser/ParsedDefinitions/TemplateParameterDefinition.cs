using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class TemplateParameterDefinition : IPositioned, IInFile, ILocated, IIdentifiable<Token>
{
    public Token Identifier { get; }
    public Uri File { get; }

    public Position Position => Identifier.Position;
    public Location Location => new(Position, File);

    public TemplateParameterDefinition(Token identifier, Uri file)
    {
        Identifier = identifier;
        File = file;
    }

    public override string ToString() => $"{Identifier}";
}
