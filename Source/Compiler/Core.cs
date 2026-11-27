using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public interface IHaveInstructionOffset
{

}

public interface IHaveCompiledType
{
    GeneralType Type { get; }
}

public interface IInContext<TContext>
{
    TContext Context { get; }
}

public enum Protection
{
    Private,
    Public,
}

public interface IIdentifiable<TIdentifier>
{
    TIdentifier Identifier { get; }
}

public interface ITemplateable
{
    TemplateDecorator? Template { get; }
}

public interface IHaveAttributes
{
    AttributeScope AttributeUsageKind { get; }
    ImmutableArray<AttributeDecorator> Attributes { get; }
}

public interface IMsilCompatible
{
    bool IsMsilCompatible { get; set; }
}

public interface IExternalFunctionDefinition
{
    string? ExternalFunctionName { get; }
}

public interface IExposeable
{
    string? ExposedFunctionName { get; }
}

public interface ICallableDefinition :
    IInFile
{

}
