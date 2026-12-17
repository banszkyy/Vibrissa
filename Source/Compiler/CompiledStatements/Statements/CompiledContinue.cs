using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledContinue : CompiledStatement
{
    public override string ToString() => StatementKeywords.Continue;
}
