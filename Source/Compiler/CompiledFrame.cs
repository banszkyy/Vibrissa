using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

class CompiledFrame
{
    public required ImmutableDictionary<string, CompiledTemplateArgument> TemplateArguments { get; init; }
    public required ImmutableArray<TemplateParameterDefinition> TemplateParameters { get; init; }
    public bool IsTemplateInstance => !TemplateArguments.IsEmpty;
    public bool AllTemplateArgumentsValid => TemplateArguments.Values.All(v => v switch
    {
        CompiledTemplateArgumentType w => w.Value.AllGenericsDefined(),
        CompiledTemplateArgumentValue w => true,
        _ => true,
    });
    public required bool IsTemplate { get; init; }
    public required ImmutableArray<CompiledParameter> CompiledParameters { get; init; }
    public required ImmutableArray<CompiledLabelDeclaration> InstructionLabels { get; init; }
    public required Stack<Scope> Scopes { get; init; }
    public required GeneralType? CurrentReturnType { get; set; }
    public required bool IsTopLevel { get; set; }
    public required bool IsEnd { get; set; }
    public HashSet<CompiledVariableDefinition> CapturedVariables { get; } = new();
    public HashSet<CompiledParameter> CapturedParameters { get; } = new();
    public bool? CapturesGlobalVariables { get; set; } = false;
    public bool IsMsilCompatible { get; set; } = true;
    public List<CompiledVariableAccess> UsedGlobals { get; } = new();

    public static CompiledFrame Empty => new()
    {
        TemplateArguments = ImmutableDictionary<string, CompiledTemplateArgument>.Empty,
        TemplateParameters = ImmutableArray<TemplateParameterDefinition>.Empty,
        IsTemplate = false,
        CompiledParameters = ImmutableArray<CompiledParameter>.Empty,
        InstructionLabels = ImmutableArray<CompiledLabelDeclaration>.Empty,
        Scopes = new(),
        CurrentReturnType = VoidType.Void,
        IsTopLevel = false,
        IsEnd = false,
    };
}
