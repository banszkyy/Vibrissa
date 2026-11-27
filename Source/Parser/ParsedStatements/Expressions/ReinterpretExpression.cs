using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class ReinterpretExpression : Expression, IHaveType
{
    public Expression PrevStatement { get; }
    public Token Keyword { get; }
    public TypeInstance Type { get; }

    public override Position Position => new(PrevStatement, Keyword, Type);

    public ReinterpretExpression(
        Expression prevStatement,
        Token keyword,
        TypeInstance type,
        Uri file) : base(file)
    {
        PrevStatement = prevStatement;
        Keyword = keyword;
        Type = type;
    }

    public override string ToString()
        => $"{SurroundingBrackets?.Start}{PrevStatement} {Keyword} {Type}{SurroundingBrackets?.End}{Semicolon}";
}
