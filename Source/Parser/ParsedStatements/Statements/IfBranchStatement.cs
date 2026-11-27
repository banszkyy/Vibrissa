using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class IfBranchStatement : BranchStatementBase
{
    public Expression Condition { get; }
    public ElseBranchStatement? Else { get; }

    public override Position Position => new(Keyword, Body, Else);

    public IfBranchStatement(
        Token keyword,
        Expression condition,
        Statement body,
        ElseBranchStatement? @else,
        Uri file)
        : base(keyword, IfPart.If, body, file)
    {
        Condition = condition;
        Else = @else;
    }
}
