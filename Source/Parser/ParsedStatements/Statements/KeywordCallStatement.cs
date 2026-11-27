using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class KeywordCallStatement : Statement, IReferenceableTo<CompiledCleanup>
{
    public CompiledCleanup? Reference { get; set; }

    public Token Keyword { get; }
    public ImmutableArray<Expression> Arguments { get; }

    public override Position Position =>
        new Position(Keyword)
        .Union(Arguments);

    public KeywordCallStatement(
        Token keyword,
        ImmutableArray<Expression> arguments,
        Uri file) : base(file)
    {
        Keyword = keyword;
        Arguments = arguments;
    }

    public override string ToString()
    {
        StringBuilder result = new();

        result.Append(Keyword);

        if (Arguments.Length > 0)
        {
            result.Append(' ');
            for (int i = 0; i < Arguments.Length; i++)
            {
                if (i > 0)
                { result.Append(", "); }
                if (result.Length >= Stringify.CozyLength)
                { result.Append("..."); break; }

                result.Append(Arguments[i]);
            }
        }

        result.Append(Semicolon);
        return result.ToString();
    }
}
