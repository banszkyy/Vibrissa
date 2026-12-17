namespace Vibrissa.Parsing.AST;

public abstract class TemplateArgumentExpression : Expression, IReferenceableTo<TemplateParameterDefinition>
{
    /// <summary>
    /// Set by the compiler
    /// </summary>
    public TemplateParameterDefinition? Reference { get; set; }

    protected TemplateArgumentExpression(Uri file) : base(file)
    {
    }
}
