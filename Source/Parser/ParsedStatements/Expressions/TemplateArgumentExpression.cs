using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public abstract class TemplateArgumentExpression : Expression, IReferenceableTo<Token>
{
    /// <summary>
    /// Set by the compiler
    /// </summary>
    public Token? Reference { get; set; }

    protected TemplateArgumentExpression(Uri file) : base(file)
    {
    }
}
