using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public class CompiledBreak : CompiledStatement
{
    public override string ToString() => StatementKeywords.Break;
}
