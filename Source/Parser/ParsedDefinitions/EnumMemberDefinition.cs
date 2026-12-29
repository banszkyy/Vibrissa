using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class EnumMemberDefinition :
    IPositioned,
    IIdentifiable<Token>,
    ILocated,
    INode
{
    public Token Identifier { get; }
    public Expression? Value { get; }
    public Uri File { get; }

    public Position Position => new(Identifier, Value);
    public Location Location => new(Position, File);

    public EnumMemberDefinition(Token identifier, Expression? value, Uri file)
    {
        Identifier = identifier;
        Value = value;
        File = file;
    }
}
