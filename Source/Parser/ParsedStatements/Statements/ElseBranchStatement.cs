using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class ElseBranchStatement : BranchStatementBase
{
    public ElseBranchStatement(
        Token keyword,
        Statement body,
        Uri file)
        : base(keyword, IfPart.Else, body, file)
    { }
}
