using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class MissingIdentifierExpression : IdentifierExpression, IMissingNode
{
    public MissingIdentifierExpression(Token token, Uri file) : base(token, file) { }

    public override string ToString() => "<missing>";
}
