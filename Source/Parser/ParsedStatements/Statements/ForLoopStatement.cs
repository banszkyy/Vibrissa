using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class ForLoopStatement : StatementWithAnyBody
{
    public Token KeywordToken { get; }
    public Statement? Initialization { get; }
    public Expression? Condition { get; }
    public Statement? Step { get; }

    public override Position Position => new(KeywordToken, Body);

    public ForLoopStatement(
        Token keyword,
        Statement? initialization,
        Expression? condition,
        Statement? step,
        Statement body,
        Uri file)
        : base(body, file)
    {
        KeywordToken = keyword;
        Initialization = initialization;
        Condition = condition;
        Step = step;
    }

    public override string ToString()
        => $"{KeywordToken} (...) {Body}{Semicolon}";
}
