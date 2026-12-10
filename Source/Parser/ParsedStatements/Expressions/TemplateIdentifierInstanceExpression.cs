using Vibrissa.Compiler;
using Vibrissa.Tokens;

namespace Vibrissa.Parsing.AST;

public class TemplateIdentifierInstanceExpression : Expression, IReferenceableTo<StatementCompiler.FunctionQueryResult<CompiledFunctionDefinition>>
{
    public Token Identifier { get; }
    public TemplateArgumentListExpression TemplateArguments { get; }
    public StatementCompiler.FunctionQueryResult<CompiledFunctionDefinition>? Reference { get; set; }

    public override Position Position => new(
        Identifier,
        TemplateArguments
    );

    public TemplateIdentifierInstanceExpression(Token identifier, TemplateArgumentListExpression templateArguments, Uri file) : base(file)
    {
        Identifier = identifier;
        TemplateArguments = templateArguments;
    }

    public override string ToString()
        => $"{Identifier}{TemplateArguments}";
}
