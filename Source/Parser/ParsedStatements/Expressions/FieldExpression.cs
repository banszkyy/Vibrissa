using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class FieldExpression : Expression,
    IReferenceableTo<object>
{
    /// <summary>
    /// Set by the compiler
    /// </summary>
    public object? Reference { get; set; }

    public Expression Object { get; }
    public Token Dot { get; }
    public Token Identifier { get; }

    public override Position Position => new(Object, Identifier);

    public FieldExpression(
        Expression @object,
        Token dot,
        Token identifier,
        Uri file) : base(file)
    {
        Object = @object;
        Dot = dot;
        Identifier = identifier;
    }

    public override string ToString()
        => $"{SurroundingBrackets?.Start}{Object}{Dot}{Identifier}{SurroundingBrackets?.End}{Semicolon}";
}
