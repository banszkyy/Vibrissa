namespace Vibrissa.Parsing.AST;

public interface INode : IPositioned
{

}

public interface IDefinition : INode, IInFile, IPositioned, ILocated
{

}
