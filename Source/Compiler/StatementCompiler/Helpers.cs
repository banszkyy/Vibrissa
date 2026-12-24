using Vibrissa.Logging;
using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Tokens;

namespace Vibrissa.Compiler;

public partial class StatementCompiler
{
    #region Fields

    readonly List<CompiledStruct> CompiledStructs = new();
    readonly List<CompiledOperatorDefinition> CompiledOperators = new();
    readonly List<CompiledFunctionDefinition> CompiledFunctions = new();
    readonly List<CompiledGeneralFunctionDefinition> CompiledGeneralFunctions = new();
    readonly List<CompiledAlias> CompiledAliases = new();
    readonly List<CompiledEnum> CompiledEnums = new();

    readonly Stack<CompiledVariableConstant> CompiledGlobalConstants = new();
    readonly Stack<CompiledVariableDefinition> CompiledGlobalVariables = new();

    public DiagnosticsCollection Diagnostics;

    readonly ImmutableArray<IExternalFunction> ExternalFunctions;
    readonly ImmutableArray<ExternalConstant> ExternalConstants;
    readonly ImmutableDictionary<string, GeneralType> InternalConstants;

    public PrimitiveType ArrayLengthType => Settings.ArrayLengthType;
    public PrimitiveType BooleanType => Settings.BooleanType;
    public int PointerSize => Settings.RuntimeInfo.PointerSize;
    public PrimitiveType SizeofStatementType => Settings.SizeofStatementType;
    public PrimitiveType ExitCodeType => Settings.ExitCodeType;

    public bool IsCached;
    readonly CompilerSettings Settings;
    readonly List<CompiledFunction> GeneratedFunctions = new();

    readonly List<TemplateInstance<CompiledFunctionDefinition>> CompilableFunctions = new();
    readonly List<TemplateInstance<CompiledOperatorDefinition>> CompilableOperators = new();
    readonly List<TemplateInstance<CompiledGeneralFunctionDefinition>> CompilableGeneralFunctions = new();

    readonly List<FunctionDefinition> OperatorDefinitions = new();
    readonly List<FunctionDefinition> FunctionDefinitions = new();
    readonly List<StructDefinition> StructDefinitions = new();
    readonly List<AliasDefinition> AliasDefinitions = new();
    readonly List<EnumDefinition> EnumDefinitions = new();
    readonly List<VariableDefinition> ConstantDefinitions = new();

    readonly List<(ImmutableArray<Statement> Statements, Uri File)> TopLevelStatements = new();

    readonly Stack<ImmutableArray<TemplateParameterDefinition>> GenericParameters = new();
    readonly ImmutableArray<UserDefinedAttribute> UserDefinedAttributes;
    readonly ImmutableHashSet<string> PreprocessorVariables;
    readonly ImmutableArray<CompiledStatement>.Builder CompiledTopLevelStatements = ImmutableArray.CreateBuilder<CompiledStatement>();
    readonly Stack<CompiledFrame> Frames;
    public ITraceLogger? Logger;

    #endregion

    enum ConstantPerfectus
    {
        None,
        Name,
        File,
    }

    bool GetConstant(string identifier, Uri file, [NotNullWhen(true)] out CompiledVariableConstant? constant, [NotNullWhen(false)] out PossibleDiagnostic? notFoundError)
    {
        constant = null;
        notFoundError = null;
        ConstantPerfectus perfectus = ConstantPerfectus.None;

        foreach (Scope item in Frames.Last.Scopes)
        {
            foreach (CompiledVariableConstant _constant in item.Constants)
            {
                if (_constant.Identifier != identifier)
                {
                    if (perfectus < ConstantPerfectus.Name ||
                        notFoundError is null)
                    { notFoundError = new PossibleDiagnostic($"Constant `{_constant.Identifier}` not found", isTellingNothing: true); }
                    continue;
                }
                perfectus = ConstantPerfectus.Name;

                if (!_constant.Definition.CanUse(file))
                {
                    if (perfectus < ConstantPerfectus.File ||
                        notFoundError is null)
                    { notFoundError = new PossibleDiagnostic($"Constant `{_constant.Identifier}` cannot be used due to its protection level"); }
                    continue;
                }
                perfectus = ConstantPerfectus.File;

                if (constant is not null)
                {
                    if (perfectus <= ConstantPerfectus.File ||
                        notFoundError is null)
                    {
                        notFoundError = new PossibleDiagnostic($"Constant `{_constant.Identifier}` not found: multiple constants found")
                            .WithRelatedInfo(ImmutableArray.Create(
                                new DiagnosticRelatedInformationAt("Constant defined here", constant.Location),
                                new DiagnosticRelatedInformationAt("Constant defined here", _constant.Location)
                            ));
                    }
                    return false;
                }

                constant = _constant;
            }
        }

        foreach (VariableDefinition _constant in ConstantDefinitions)
        {
            if (_constant.Identifier.Content != identifier)
            {
                if (perfectus < ConstantPerfectus.Name ||
                    notFoundError is null)
                { notFoundError = new PossibleDiagnostic($"Constant `{identifier}` not found", isTellingNothing: true); }
                continue;
            }
            perfectus = ConstantPerfectus.Name;

            if (!_constant.CanUse(file))
            {
                if (perfectus < ConstantPerfectus.File ||
                    notFoundError is null)
                { notFoundError = new PossibleDiagnostic($"Constant `{identifier}` cannot be used due to its protection level"); }
                continue;
            }
            perfectus = ConstantPerfectus.File;

            if (constant is not null)
            {
                if (perfectus <= ConstantPerfectus.File ||
                    notFoundError is null)
                {
                    notFoundError = new PossibleDiagnostic($"Constant `{identifier}` not found: multiple constants found")
                        .WithRelatedInfo(ImmutableArray.Create(
                            new DiagnosticRelatedInformationAt("Constant defined here", constant.Location),
                            new DiagnosticRelatedInformationAt("Constant defined here", _constant.Location)
                        ));
                }
                return false;
            }

            if (!CompiledGlobalConstants.TryGetValue(v => Utils.ReferenceEquals(v.Definition, _constant), out constant))
            {
                if (!CompileConstant(_constant, out constant))
                {
                    continue;
                }

                CompiledGlobalConstants.Add(constant);
            }
        }

        if (constant is null)
        {
            notFoundError = new PossibleDiagnostic($"Constant `{identifier}` not found", isTellingNothing: true);
            return false;
        }

        return true;
    }

    bool StatementCanBeDeallocated(ArgumentExpression statement, out bool explicitly)
    {
        if (statement.Modifier?.Content == ModifierKeywords.Temp)
        {
            if (statement.Value is
                LiteralExpression or
                BinaryOperatorCallExpression or
                UnaryOperatorCallExpression)
            {
                Diagnostics.Add(DiagnosticAt.Hint($"Unnecessary explicit temp modifier (`{statement.Value.GetType().Name}` statements are implicitly deallocated)", statement.Modifier, statement.File).WithTag(DiagnosticTag.Unnecessary));
            }

            explicitly = true;
            return true;
        }

        if (statement.Value is LiteralExpression)
        {
            explicitly = false;
            return true;
        }

        if (statement.Value is BinaryOperatorCallExpression)
        {
            explicitly = false;
            return true;
        }

        if (statement.Value is UnaryOperatorCallExpression)
        {
            explicitly = false;
            return true;
        }

        explicitly = default;
        return false;
    }

    public static bool AllowDeallocate(GeneralType type) => type.Is<PointerType>() || (type.Is(out FunctionType? functionType) && functionType.HasClosure) || type is UnresolvedTemplateType;

    public static bool TemplateArgumentsEquals(ImmutableDictionary<string, CompiledTemplateArgument>? a, ImmutableDictionary<string, CompiledTemplateArgument>? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        if (a.Count != b.Count) return false;
        foreach ((string? key, CompiledTemplateArgument? v) in a)
        {
            if (!b.TryGetValue(key, out CompiledTemplateArgument? w)) return false;
            switch (v, w)
            {
                case (CompiledTemplateArgumentType x, CompiledTemplateArgumentType y):
                {
                    if (!x.Value.Equals(y.Value)) return false;
                    break;
                }
                case (CompiledTemplateArgumentValue x, CompiledTemplateArgumentValue y):
                {
                    if (!x.Value.Equals(y.Value)) return false;
                    break;
                }
                default:
                    return false;
            }
        }
        return true;
    }

    static bool FunctionEquals<TFunction>(TemplateInstance<TFunction> a, FunctionMatch<TFunction> b) where TFunction : class
    {
        return Utils.ReferenceEquals(a.Template, b.Definition) && TemplateArgumentsEquals(a.TemplateArguments, b.TemplateArguments);
    }

    #region AddCompilable()

    void AddCompilable(TemplateInstance<CompiledFunctionDefinition> compilable)
    {
        foreach (TemplateInstance<CompiledFunctionDefinition> v in CompilableFunctions)
        {
            if (v.Template.IsSame(compilable.Template)
                && TemplateArgumentsEquals(v.TemplateArguments, compilable.TemplateArguments))
            { return; }
        }
        CompilableFunctions.Add(compilable);
    }

    void AddCompilable(TemplateInstance<CompiledOperatorDefinition> compilable)
    {
        foreach (TemplateInstance<CompiledOperatorDefinition> v in CompilableOperators)
        {
            if (v.Template.IsSame(compilable.Template)
                && TemplateArgumentsEquals(v.TemplateArguments, compilable.TemplateArguments))
            { return; }
        }
        CompilableOperators.Add(compilable);
    }

    void AddCompilable(TemplateInstance<CompiledGeneralFunctionDefinition> compilable)
    {
        foreach (TemplateInstance<CompiledGeneralFunctionDefinition> v in CompilableGeneralFunctions)
        {
            if (v.Template.IsSame(compilable.Template)
                && TemplateArgumentsEquals(v.TemplateArguments, compilable.TemplateArguments))
            { return; }
        }
        CompilableGeneralFunctions.Add(compilable);
    }

    #endregion

    bool GetLocalSymbolType(IdentifierExpression symbolName, [NotNullWhen(true)] out GeneralType? type)
    {
        if (GetVariable(symbolName.Content, out CompiledVariableDefinition? variable, out _))
        {
            type = variable.Type;
            return true;
        }

        if (GetParameter(symbolName.Content, out CompiledParameter? parameter, out _))
        {
            type = parameter.Type;
            return true;
        }

        type = null;
        return false;
    }

    #region Get Functions ...

    public readonly struct Functions<TFunction> where TFunction : notnull
    {
        public IEnumerable<TFunction> Compiled { get; init; }
        public IEnumerable<TemplateInstance<TFunction>> Compilable { get; init; }
    }

    [DebuggerStepThrough]
    Functions<CompiledFunctionDefinition> GetFunctions() => new()
    {
        Compiled = CompiledFunctions,
        Compilable = CompilableFunctions,
    };

    [DebuggerStepThrough]
    Functions<CompiledOperatorDefinition> GetOperators() => new()
    {
        Compiled = CompiledOperators,
        Compilable = CompilableOperators,
    };

    [DebuggerStepThrough]
    Functions<CompiledGeneralFunctionDefinition> GetGeneralFunctions() => new()
    {
        Compiled = CompiledGeneralFunctions,
        Compilable = CompilableGeneralFunctions,
    };

    bool GetIndexGetter(
        CompiledExpression prevType,
        CompiledExpression indexType,
        Uri relevantFile,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledFunctionDefinition>>? addCompilable = null)
    {
        ImmutableArray<CompiledExpression> arguments = ImmutableArray.Create(prevType, indexType);
        FunctionQuery<CompiledFunctionDefinition, CompiledExpression> query = FunctionQuery.Create(BuiltinFunctionIdentifiers.IndexerGet, arguments, null, relevantFile, null, addCompilable);
        return GetFunction(
            GetFunctions(),
            "function",
            CompiledFunctionDefinition.ToReadable(BuiltinFunctionIdentifiers.IndexerGet, arguments.Select(v => v.Type.ToString()), null),

            query,

            out result,
            out error
        ) && result.Success;
    }

    bool GetIndexSetter(
        CompiledExpression prevType,
        CompiledExpression elementType,
        CompiledExpression indexType,
        Uri relevantFile,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledFunctionDefinition>>? addCompilable = null)
    {
        ImmutableArray<CompiledExpression> arguments = ImmutableArray.Create(prevType, indexType, elementType);
        FunctionQuery<CompiledFunctionDefinition, CompiledExpression> query = FunctionQuery.Create(BuiltinFunctionIdentifiers.IndexerSet, arguments, null, relevantFile, null, addCompilable);
        return GetFunction(
            GetFunctions(),
            "function",
            CompiledFunctionDefinition.ToReadable(BuiltinFunctionIdentifiers.IndexerSet, arguments.Select(v => v.Type.ToString()), null),

            query,

            out result,
            out error
        ) && result.Success;
    }

    bool TryGetBuiltinFunction(
        string builtinName,
        ImmutableArray<CompiledExpression> arguments,
        Uri relevantFile,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledFunctionDefinition>>? addCompilable = null)
    {
        IEnumerable<CompiledFunctionDefinition> builtinCompiledFunctions =
            CompiledFunctions
            .Where(v => v.Definition.BuiltinFunctionName == builtinName);

        IEnumerable<TemplateInstance<CompiledFunctionDefinition>> builtinCompilableFunctions =
            CompilableFunctions
            .Where(v => v.Template.Definition.BuiltinFunctionName == builtinName);

        FunctionQuery<CompiledFunctionDefinition, CompiledExpression> query = FunctionQuery.Create(null as string, arguments, null, relevantFile, null, addCompilable);

        return GetFunction(
            new Functions<CompiledFunctionDefinition>()
            {
                Compiled = builtinCompiledFunctions,
                Compilable = builtinCompilableFunctions,
            },
            "builtin function",
            $"[{AttributeConstants.BuiltinIdentifier}(\"{builtinName}\")] ?({string.Join(", ", arguments)})",

            query,

            out result,
            out error
        );
    }

    bool GetOperator(
        string identifier,
        ImmutableArray<CompiledExpression> arguments,
        Uri relevantFile,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledOperatorDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledOperatorDefinition>>? addCompilable = null)
    {
        FunctionQuery<CompiledOperatorDefinition, CompiledExpression> query = FunctionQuery.Create(
            identifier,
            arguments,
            null,
            relevantFile,
            null,
            addCompilable);
        return GetFunction(
            GetOperators(),
            "operator",
            CompiledFunctionDefinition.ToReadable(identifier, arguments.Select(v => v.Type.ToString()), null),

            query,

            out result,
            out error
        ) && result.Success;
    }

    bool GetGeneralFunction(
        GeneralType context,
        ImmutableArray<GeneralType> arguments,
        string identifier,
        Uri relevantFile,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledGeneralFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledGeneralFunctionDefinition>>? addCompilable = null)
    {
        IEnumerable<CompiledGeneralFunctionDefinition> compiledGeneralFunctionsInContext =
            CompiledGeneralFunctions
            .Where(v => ContextIs(v, context));

        IEnumerable<TemplateInstance<CompiledGeneralFunctionDefinition>> compilableGeneralFunctionsInContext =
            CompilableGeneralFunctions
            .Where(v => ContextIs(v.Template, context));

        return GetFunction(
            new Functions<CompiledGeneralFunctionDefinition>()
            {
                Compiled = compiledGeneralFunctionsInContext,
                Compilable = compilableGeneralFunctionsInContext,
            },
            "general function",
            CompiledFunctionDefinition.ToReadable(identifier, arguments.Select(v => v.ToString()), null),

            FunctionQuery.Create(identifier, arguments, null, relevantFile, null, addCompilable),

            out result,
            out error
        );
    }

    bool GetGeneralFunction(
        GeneralType context,
        ImmutableArray<CompiledExpression> arguments,
        string identifier,
        Uri relevantFile,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledGeneralFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledGeneralFunctionDefinition>>? addCompilable = null)
    {
        IEnumerable<CompiledGeneralFunctionDefinition> compiledGeneralFunctionsInContext =
            CompiledGeneralFunctions
            .Where(v => ContextIs(v, context));

        IEnumerable<TemplateInstance<CompiledGeneralFunctionDefinition>> compilableGeneralFunctionsInContext =
            CompilableGeneralFunctions
            .Where(v => ContextIs(v.Template, context));

        return GetFunction(
            new Functions<CompiledGeneralFunctionDefinition>()
            {
                Compiled = compiledGeneralFunctionsInContext,
                Compilable = compilableGeneralFunctionsInContext,
            },
            "general function",
            CompiledFunctionDefinition.ToReadable(identifier, arguments.Select(v => v.ToString()), null),

            FunctionQuery.Create(identifier, arguments, null, relevantFile, null, addCompilable),

            out result,
            out error
        );
    }

    bool GetFunction(
        string identifier,
        GeneralType? type,
        ImmutableArray<CompiledTemplateArgument>? templateArguments,
        Uri file,
        [NotNullWhen(true)] out FunctionQueryResult<CompiledFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledFunctionDefinition>>? addCompilable = null)
    {
        if (type is null || !type.Is(out FunctionType? functionType))
        {
            return GetFunction(
                GetFunctions(),
                "function",
                CompiledFunctionDefinition.ToReadable(identifier, null, null),

                FunctionQuery.Create<CompiledFunctionDefinition>(identifier, templateArguments, file),
                out result,
                out error
            );
        }

        return GetFunction(
            GetFunctions(),
            "function",
            CompiledFunctionDefinition.ToReadable(identifier, functionType.Parameters.Select(v => v.ToString()), functionType.ReturnType.ToString()),

            FunctionQuery.Create(identifier, functionType.Parameters, templateArguments, file, functionType.ReturnType, addCompilable),
            out result,
            out error
        );
    }

    bool GetFunction(
        string identifier,
        ImmutableArray<CompiledExpression> arguments,
        ImmutableArray<CompiledTemplateArgument>? templateArguments,
        Uri file,

        [NotNullWhen(true)] out FunctionQueryResult<CompiledFunctionDefinition>? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error,
        Action<TemplateInstance<CompiledFunctionDefinition>>? addCompilable = null)
    {
        FunctionQuery<CompiledFunctionDefinition, CompiledExpression> query = FunctionQuery.Create(
            identifier,
            arguments,
            templateArguments,
            file,
            null,
            addCompilable);
        return GetFunction(
            GetFunctions(),
            "function",
            CompiledFunctionDefinition.ToReadable(identifier, arguments.Select(v => v.Type.ToString()), null),

            query,
            out result,
            out error
        );
    }

    #endregion

    static bool ContextIs(CompiledGeneralFunctionDefinition function, GeneralType type) =>
        type.Is(out StructType? structType) &&
        function.Context is not null &&
        Utils.ReferenceEquals(function.Context, structType.Struct);

    #region CompileConstant()

    bool CompileConstant(VariableDefinition variableDefinition, [NotNullWhen(true)] out CompiledVariableConstant? result)
    {
        result = null;
        variableDefinition.Identifier.AnalyzedType = TokenAnalyzedType.ConstantName;

        if (!CompilingDefinitionStack.Add(variableDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Circular reference", variableDefinition));
            return false;
        }

        //if (GetConstant(variableDefinition.Identifier.Content, variableDefinition.File, out _, out _))
        //{ Diagnostics.Add(DiagnosticAt.Error($"Constant `{variableDefinition.Identifier}` already defined", variableDefinition.Identifier, variableDefinition.File)); }

        CompileVariableAttributes(variableDefinition);

        GeneralType? constantType = null;
        if (variableDefinition.Type != StatementKeywords.Var)
        {
            CompileType(variableDefinition.Type, out constantType, Diagnostics);
        }

        CompiledValue constantValue;

        if (variableDefinition.ExternalConstantName is not null)
        {
            ExternalConstant? externalConstant = ExternalConstants.FirstOrDefault(v => v.Name == variableDefinition.ExternalConstantName);
            if (externalConstant is not null)
            {
                constantValue = externalConstant.Value;
                goto gotExternalValue;
            }
            else if (variableDefinition.InitialValue is null)
            {
                Diagnostics.Add(DiagnosticAt.Error($"External constant `{variableDefinition.ExternalConstantName}` not found", variableDefinition));
                constantValue = default;
            }
        }

        if (variableDefinition.InternalConstantName is not null)
        {
            if (!InternalConstants.TryGetValue(variableDefinition.InternalConstantName, out GeneralType? internalConstantType))
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Internal constant `{variableDefinition.InternalConstantName}` not found", variableDefinition));
            }
            else
            {
                constantType ??= internalConstantType;

                if (!GetInitialValue(constantType, out constantValue))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Invalid type `{constantType}` specified for internal constant", variableDefinition.Type));
                    constantValue = default;
                }

                goto gotExternalValue;
            }
        }

        if (variableDefinition.InitialValue is null)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Constant value must have initial value", variableDefinition));
            constantValue = default;
        }
        else
        {
            if (CompileExpression(variableDefinition.InitialValue, out CompiledExpression? compiledInitialValue, constantType))
            {
                if (!TryCompute(compiledInitialValue, out constantValue, out PossibleDiagnostic? evaluationError))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Constant value must be evaluated at compile-time", variableDefinition.InitialValue).WithSuberrors(evaluationError.ToError(variableDefinition.InitialValue)));
                    constantValue = default;
                }
            }
            else
            {
                constantValue = default;
            }
        }

    gotExternalValue:

        if (constantType is not null)
        {
            if (!constantValue.IsNull && constantType.Is(out PrimitiveType? primitiveType))
            {
                if (!constantValue.TryCast(primitiveType.RuntimeType, out CompiledValue castedConstantValue))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Can't cast constant value {constantValue} of type `{constantValue.Type}` to {constantType}", variableDefinition.InitialValue?.Location ?? variableDefinition.Location));
                }
                else
                {
                    constantValue = castedConstantValue;
                }
            }
        }
        else
        {
            if (!CompileType(constantValue.Type, out constantType, out PossibleDiagnostic? typeError))
            {
                Diagnostics.Add(typeError.ToError(variableDefinition.InitialValue?.Location ?? variableDefinition.Location));
                CompilingDefinitionStack.Remove(variableDefinition);
                return false;
            }
        }

        result = new CompiledVariableConstant(constantValue, constantType, variableDefinition);
        SetStatementReference(variableDefinition, result);
        CompilingDefinitionStack.Remove(variableDefinition);
        return true;
    }

    #endregion

    #region GetStruct()

    public enum StructMatch
    {
        None,
        IdentifierMatches,
        ProtectionValid,
        FileMatches,
    }

    bool GetStruct(
        string structName,
        int? templateParameterCount,
        Uri relevantFile,

        [NotNullWhen(true)] out StructDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
        => GetStruct(
            StructDefinitions,

            structName,
            templateParameterCount,
            relevantFile,

            out result,
            out error);

    public static bool GetStruct(
        IEnumerable<StructDefinition> structs,

        string structName,
        int? templateParameterCount,
        Uri relevantFile,

        [NotNullWhen(true)] out StructDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        MatchList<DefinitionMatch<StructDefinition>, StructDefinition> candidates = new();

        foreach (StructDefinition @struct in structs)
        {
            DefinitionMatch<StructDefinition> match = new()
            {
                Definition = @struct,
                Errors = new(),
            };

            if (structName is null)
            {
                match.IsIdentifierMatched = true;
                match.IdentifierBadness = 0;
            }
            else if (@struct.Identifier.Equals(structName))
            {
                match.IsIdentifierMatched = true;
                match.IdentifierBadness = 0;
            }
            else
            {
                match.IsIdentifierMatched = false;
                match.IdentifierBadness = 2;

                if (structName.ToLowerInvariant() == @struct.Identifier.Content.ToLowerInvariant())
                {
                    match.IdentifierBadness = 1;
                }

                if (match.IdentifierBadness == 1)
                {
                    match.Errors.Add(new PossibleDiagnostic($"Struct `{structName}` does not match with `{@struct.Identifier}`")
                        .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Struct `{@struct.Identifier}` defined here", @struct.Location)));
                }
                else
                {
                    continue;
                }
            }

            if (relevantFile is null || @struct.File == relevantFile)
            {
                match.IsFileMatches = true;
            }

            if (relevantFile is null || @struct.CanUse(relevantFile))
            {
                match.IsProtectionRespected = true;
            }
            else
            {
                match.Errors.Add(new PossibleDiagnostic($"Cannot use struct `{@struct.Identifier}` due it's protection level")
                    .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Struct `{@struct.Identifier}` defined here", @struct.Location)));
            }

            if (@struct.Template is null)
            {
                if (!templateParameterCount.HasValue)
                {
                    match.IsTemplateArgumentCountMatches = true;
                }
                else
                {
                    match.Errors.Add(new PossibleDiagnostic($"Struct `{@struct.Identifier}` doesn't have template parameters")
                        .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Struct `{@struct.Identifier}` defined here", @struct.Location)));
                }
            }
            else
            {
                if (templateParameterCount.HasValue && templateParameterCount.Value == @struct.Template.Parameters.Length)
                {
                    match.IsTemplateArgumentCountMatches = true;
                }
                else
                {
                    match.Errors.Add(new PossibleDiagnostic($"Wrong number of template parameters used for struct `{@struct.Identifier}`: expected {@struct.Template.Parameters.Length} used {templateParameterCount ?? 0}")
                        .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Struct `{@struct.Identifier}` defined here", @struct.Location)));
                }
            }

            candidates.Add(match);
        }

        if (candidates.Count == 0)
        {
            error = new PossibleDiagnostic($"Struct `{structName}` not found", isTellingNothing: true);
            result = null;
            return false;
        }

        if (candidates.Count > 1)
        {
            error = new PossibleDiagnostic($"Multiple structs matched")
                .WithRelatedInfo(candidates.ToImmutableArray(v => new DiagnosticRelatedInformationAt($"Struct `{v.Definition.Identifier}` defined here", v.Definition.Location)));
            result = null;
            return false;
        }

        if (candidates[0].Errors.Count > 0)
        {
            error = new PossibleDiagnostic($"Struct `{structName}` not found", candidates[0].Errors.ToImmutableArray(), isTellingNothing: true);
            result = candidates[0].Definition;
            return false;
        }

        error = null;
        result = candidates[0].Definition;
        return true;
    }

    #endregion

    #region GetAlias()

    bool GetAlias(
        string aliasName,
        Uri relevantFile,

        [NotNullWhen(true)] out AliasDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
        => GetAlias(
            AliasDefinitions,

            aliasName,
            relevantFile,

            out result,
            out error);

    public static bool GetAlias(
        IEnumerable<AliasDefinition> aliases,

        string aliasName,
        Uri relevantFile,

        [NotNullWhen(true)] out AliasDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        MatchList<DefinitionMatch<AliasDefinition>, AliasDefinition> candidates = new();

        foreach (AliasDefinition alias in aliases)
        {
            DefinitionMatch<AliasDefinition> match = new()
            {
                Definition = alias,
                Errors = new(),
            };

            if (aliasName is null)
            {
                match.IsIdentifierMatched = true;
                match.IdentifierBadness = 0;
            }
            else if (alias.Identifier.Equals(aliasName))
            {
                match.IsIdentifierMatched = true;
                match.IdentifierBadness = 0;
            }
            else
            {
                match.IsIdentifierMatched = false;
                match.IdentifierBadness = 2;

                if (aliasName.ToLowerInvariant() == alias.Identifier.Content.ToLowerInvariant())
                {
                    match.IdentifierBadness = 1;
                }

                if (match.IdentifierBadness == 1)
                {
                    match.Errors.Add(new PossibleDiagnostic($"Alias `{aliasName}` does not match with `{alias.Identifier}`")
                        .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Alias `{alias.Identifier}` defined here", alias.Location)));
                }
                else
                {
                    continue;
                }
            }

            if (relevantFile is null || alias.File == relevantFile)
            {
                match.IsFileMatches = true;
            }

            if (relevantFile is null || alias.CanUse(relevantFile))
            {
                match.IsProtectionRespected = true;
            }
            else
            {
                match.Errors.Add(new PossibleDiagnostic($"Cannot use alias `{alias.Identifier}` due it's protection level")
                    .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Alias `{alias.Identifier}` defined here", alias.Location)));
            }

            match.IsTemplateArgumentCountMatches = true;

            candidates.Add(match);
        }

        if (candidates.Count == 0)
        {
            error = new PossibleDiagnostic($"Alias `{aliasName}` not found", isTellingNothing: true);
            result = null;
            return false;
        }

        if (candidates.Count > 1)
        {
            error = new PossibleDiagnostic($"Multiple aliases matched")
                .WithRelatedInfo(candidates.ToImmutableArray(v => new DiagnosticRelatedInformationAt($"Alias `{v.Definition.Identifier}` defined here", v.Definition.Location)));
            result = null;
            return false;
        }

        if (candidates[0].Errors.Count > 0)
        {
            error = new PossibleDiagnostic($"Alias `{aliasName}` not found", candidates[0].Errors.ToImmutableArray(), isTellingNothing: true);
            result = candidates[0].Definition;
            return false;
        }

        error = null;
        result = candidates[0].Definition;
        return true;
    }

    #endregion

    #region GetEnum()

    bool GetEnum(
        string enumName,
        Uri relevantFile,

        [NotNullWhen(true)] out CompiledEnum? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!GetEnum(
                enumName,
                relevantFile,

                out EnumDefinition? result2,
                out error))
        {
            result = null;
            return false;
        }

        result = CompiledEnums.First(v => Utils.ReferenceEquals(v.Definition, result2));
        return true;
    }

    bool GetEnum(
        string enumName,
        Uri relevantFile,

        [NotNullWhen(true)] out EnumDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
        => GetEnum(
            EnumDefinitions,

            enumName,
            relevantFile,

            out result,
            out error);

    public static bool GetEnum(
        IEnumerable<EnumDefinition> enums,

        string enumName,
        Uri relevantFile,

        [NotNullWhen(true)] out EnumDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        MatchList<DefinitionMatch<EnumDefinition>, EnumDefinition> candidates = new();

        foreach (EnumDefinition @enum in enums)
        {
            DefinitionMatch<EnumDefinition> match = new()
            {
                Definition = @enum,
                Errors = new(),
            };

            if (enumName is null)
            {
                match.IsIdentifierMatched = true;
                match.IdentifierBadness = 0;
            }
            else if (@enum.Identifier.Equals(enumName))
            {
                match.IsIdentifierMatched = true;
                match.IdentifierBadness = 0;
            }
            else
            {
                match.IsIdentifierMatched = false;
                match.IdentifierBadness = 2;

                if (enumName.ToLowerInvariant() == @enum.Identifier.Content.ToLowerInvariant())
                {
                    match.IdentifierBadness = 1;
                }

                if (match.IdentifierBadness == 1)
                {
                    match.Errors.Add(new PossibleDiagnostic($"Enum `{enumName}` does not match with `{@enum.Identifier}`")
                        .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Enum `{@enum.Identifier}` defined here", @enum.Location)));
                }
                else
                {
                    continue;
                }
            }

            if (relevantFile is null || @enum.File == relevantFile)
            {
                match.IsFileMatches = true;
            }

            if (relevantFile is null || @enum.CanUse(relevantFile))
            {
                match.IsProtectionRespected = true;
            }
            else
            {
                match.Errors.Add(new PossibleDiagnostic($"Cannot use enum `{@enum.Identifier}` due it's protection level")
                    .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Enum `{@enum.Identifier}` defined here", @enum.Location)));
            }

            match.IsTemplateArgumentCountMatches = true;

            candidates.Add(match);
        }

        if (candidates.Count == 0)
        {
            error = new PossibleDiagnostic($"Enum `{enumName}` not found", isTellingNothing: true);
            result = null;
            return false;
        }

        if (candidates.Count > 1)
        {
            error = new PossibleDiagnostic($"Multiple enums matched")
                .WithRelatedInfo(candidates.ToImmutableArray(v => new DiagnosticRelatedInformationAt($"Enum `{v.Definition.Identifier}` defined here", v.Definition.Location)));
            result = null;
            return false;
        }

        if (candidates[0].Errors.Count > 0)
        {
            error = new PossibleDiagnostic($"Enum `{enumName}` not found", candidates[0].Errors.ToImmutableArray(), isTellingNothing: true);
            result = candidates[0].Definition;
            return false;
        }

        error = null;
        result = candidates[0].Definition;
        return true;
    }

    #endregion

    public enum GlobalVariablePerfectus
    {
        None,

        /// <summary>
        /// The identifier is good
        /// </summary>
        Identifier,

        /// <summary>
        /// Boundary between good and bad global variables
        /// </summary>
        Good,

        // == MATCHED --> Searching for the most relevant global variable ==

        /// <summary>
        /// The global variable is in the same file
        /// </summary>
        File,
    }

    bool GetVariable(string variableName, [NotNullWhen(true)] out CompiledVariableDefinition? compiledVariable, [NotNullWhen(false)] out PossibleDiagnostic? error) => GetVariable(variableName, Frames.Last, out compiledVariable, out error);

    static bool GetVariable(string variableName, CompiledFrame frame, [NotNullWhen(true)] out CompiledVariableDefinition? compiledVariable, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        foreach (Scope scope in frame.Scopes)
        {
            foreach (CompiledVariableDefinition compiledVariable_ in scope.Variables)
            {
                if (compiledVariable_.Identifier == variableName)
                {
                    compiledVariable = compiledVariable_;
                    error = null;
                    return true;
                }
            }
        }

        error = new PossibleDiagnostic($"Variable `{variableName}` not found", isTellingNothing: true);
        compiledVariable = null;
        return false;
    }

    bool GetGlobalVariable(
        string variableName,
        Uri relevantFile,

        [NotNullWhen(true)] out CompiledVariableDefinition? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        CompiledVariableDefinition? result_ = default;
        PossibleDiagnostic? error_ = null;

        GlobalVariablePerfectus perfectus = GlobalVariablePerfectus.None;

        static GlobalVariablePerfectus Max(GlobalVariablePerfectus a, GlobalVariablePerfectus b) => a > b ? a : b;

        bool HandleIdentifier(CompiledVariableDefinition variable)
        {
            if (variableName is not null &&
                variable.Identifier != variableName)
            { return false; }

            perfectus = Max(perfectus, GlobalVariablePerfectus.Identifier);
            return true;
        }

        bool HandleFile(CompiledVariableDefinition variable)
        {
            if (relevantFile is null ||
                variable.Location.File != relevantFile)
            {
                // Not in the same file
                return false;
            }

            if (perfectus >= GlobalVariablePerfectus.File)
            {
                error_ = new PossibleDiagnostic($"Global variable `{variableName}` not found: multiple variables matched in the same file");
                if (result_ is not null)
                {
                    error_ = error_.WithRelatedInfo(ImmutableArray.Create(
                        new DiagnosticRelatedInformationAt("Global variable defined here", variable.Location),
                        new DiagnosticRelatedInformationAt("Global variable defined here", result_.Location)
                    ));
                }
                // Debugger.Break();
            }

            perfectus = GlobalVariablePerfectus.File;
            result_ = variable;
            return true;
        }

        foreach (CompiledVariableDefinition variable in CompiledGlobalVariables)
        {
            if (!HandleIdentifier(variable))
            { continue; }

            // MATCHED --> Searching for most relevant global variable

            if (perfectus < GlobalVariablePerfectus.Good)
            {
                result_ = variable;
                perfectus = GlobalVariablePerfectus.Good;
            }

            if (!HandleFile(variable))
            { continue; }
        }

        if (result_ is not null && perfectus >= GlobalVariablePerfectus.Good)
        {
            result = result_;
            error = error_;
            return true;
        }

        error = error_ ?? new PossibleDiagnostic($"Global variable `{variableName}` not found", isTellingNothing: true);
        result = null;
        return false;
    }

    bool GetParameter(string parameterName, [NotNullWhen(true)] out CompiledParameter? parameter, [NotNullWhen(false)] out PossibleDiagnostic? error) => GetParameter(parameterName, Frames.Last, out parameter, out error);

    static bool GetParameter(string parameterName, CompiledFrame frame, [NotNullWhen(true)] out CompiledParameter? parameter, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        foreach (CompiledParameter compiledParameter in frame.CompiledParameters)
        {
            if (compiledParameter.Identifier == parameterName)
            {
                parameter = compiledParameter;
                error = null;
                return true;
            }
        }

        error = new PossibleDiagnostic($"Parameter `{parameterName}` not found", isTellingNothing: true);
        parameter = null;
        return false;
    }

    bool GetInstructionLabel(string identifier, [NotNullWhen(true)] out CompiledLabelDeclaration? instructionLabel, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        foreach (CompiledLabelDeclaration compiledInstructionLabel in Frames[^1].InstructionLabels)
        {
            if (compiledInstructionLabel.Identifier != identifier) continue;
            instructionLabel = compiledInstructionLabel;
            error = null;
            return true;
        }

        foreach (CompiledLabelDeclaration compiledInstructionLabel in Frames[0].InstructionLabels)
        {
            if (compiledInstructionLabel.Identifier != identifier) continue;
            instructionLabel = compiledInstructionLabel;
            error = null;
            return true;
        }

        error = new PossibleDiagnostic($"Instruction label `{identifier}` not found", isTellingNothing: true);
        instructionLabel = null;
        return false;
    }

    public static bool IsLValue(CompiledExpression expression, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        switch (expression)
        {
            case CompiledVariableAccess:
            case CompiledParameterAccess:
            case CompiledExpressionVariableAccess:
                return true;
            case CompiledFieldAccess fieldAccess:
            {
                if (fieldAccess.Object.Type.Is<IReferenceType>()) return true;
                if (!IsLValue(fieldAccess.Object, out error)) return false;
                return true;
            }
            case CompiledElementAccess elementAccess:
            {
                if (elementAccess.Base.Type.Is<IReferenceType>()) return true;
                if (!IsLValue(elementAccess.Base, out error)) return false;
                return true;
            }
            default:
                error = new PossibleDiagnostic($"Expression doesn't have an address", expression);
                return false;
        }
    }

    public enum CastLevel
    {
        None,
        Fine,
        EmptyClosuring,
        Dereference,
        GotReferenceOf,
        GotReferenceOfObject,
        ConstantCasting,
        OperatorTypeAdjusting,
        LiteralTypeAdjusting,
        Assignable,
        InheritanceEquals,
        Equals,
    }

    public enum ImmediateTypeContext
    {
        None,
        TemplateArgument,
        Reference,
    }

    public static bool IsAssignable(GeneralType source, GeneralType? destination, [NotNullWhen(false)] out PossibleDiagnostic? error, out CastLevel castLevel, Dictionary<string, CompiledTemplateArgument>? templateArguments = null, ImmediateTypeContext immediateTypeContext = ImmediateTypeContext.None)
    {
        error = null;
        castLevel = CastLevel.Fine;

        if (destination is null) return true;
        if (destination is UnknownType) return true;
        if (source is UnresolvedTemplateType) return true;

        castLevel = CastLevel.None;

        if (templateArguments is not null)
        {
            ResolveTemplateParameters(destination, source, out _, templateArguments);
            source = GeneralType.TryInsertTemplateParameters(source, templateArguments);
            destination = GeneralType.TryInsertTemplateParameters(destination, templateArguments);
        }

        if (destination.Equals(source))
        {
            castLevel = CastLevel.Equals;
            return true;
        }

        if (destination.SameAs(AnyType.Any))
        {
            castLevel = CastLevel.Assignable;
            return true;
        }

        switch (source.FinalValue, destination.FinalValue)
        {
            case (ArrayType srcArrayType, ArrayType dstArrayType):
                if (IsAssignable(srcArrayType.Of, dstArrayType.Of, out error, out castLevel, templateArguments, ImmediateTypeContext.None))
                {
                    if (dstArrayType.Length is not null)
                    {
                        if (srcArrayType.Length is null)
                        {
                            error = new PossibleDiagnostic($"Cannot assign array without length to an array with length");
                        }
                        else if (!srcArrayType.Length.SameAs(dstArrayType.Length))
                        {
                            error = new PossibleDiagnostic($"Cannot assign {srcArrayType.Length} to {dstArrayType.Length}");
                        }
                        else
                        {
                            return true;
                        }
                    }

                    if (srcArrayType.Length is not null && dstArrayType.Length is null)
                    {
                        castLevel = castLevel > CastLevel.Assignable ? CastLevel.Assignable : castLevel;
                        return true;
                    }
                }
                break;
            case (PointerType srcPointerType, ReferenceType destReferenceType):
                if (IsAssignable(srcPointerType.To, destReferenceType.To, out error, out castLevel, templateArguments, ImmediateTypeContext.Reference))
                {
                    return true;
                }
                break;
            case (IReferenceType srcPointer, IReferenceType dstPointer):
                if (IsAssignable(srcPointer.To, dstPointer.To, out error, out castLevel, templateArguments, ImmediateTypeContext.Reference))
                {
                    return true;
                }
                break;
            case (FunctionType, PointerType dstPointer):
                if (dstPointer.To.SameAs(AnyType.Any))
                {
                    castLevel = CastLevel.Assignable;
                    return true;
                }
                break;
            case (StructType srcStructType, StructType):
            {
                if (immediateTypeContext == ImmediateTypeContext.Reference
                    && srcStructType.Struct.Parent is not null
                    && IsAssignable(srcStructType.Struct.Parent, destination, out error, out castLevel, templateArguments, ImmediateTypeContext.Reference))
                {
                    castLevel = CastLevel.InheritanceEquals;
                    return true;
                }
                break;
            }
            case (UnknownType, _):
                castLevel = CastLevel.Fine;
                return true;
            case (_, UnknownType):
                castLevel = CastLevel.Fine;
                return true;
            case (UnresolvedTemplateType, _):
                castLevel = CastLevel.Fine;
                return true;
            default: break;
        }

        error = new($"Cannot assign value of type `{source}` to target of type `{destination}`");
        return false;
    }

    public bool IsAssignable(CompiledExpression value, GeneralType? destination, out CompiledExpression assignedValue, [NotNullWhen(false)] out PossibleDiagnostic? error, out CastLevel castLevel, Dictionary<string, CompiledTemplateArgument>? templateArguments = null, ImmediateTypeContext immediateTypeContext = ImmediateTypeContext.None)
    {
        assignedValue = value;
        error = null;
        castLevel = CastLevel.Fine;

        if (destination is null) return true;

        castLevel = CastLevel.None;

        if (IsAssignable(value.Type, destination, out error, out castLevel, templateArguments, immediateTypeContext)) return true;

        if (destination.Is(out ReferenceType? definitionRefType))
        {
            if (IsAssignable(value.Type, definitionRefType.To, out PossibleDiagnostic? suberror, out CastLevel subcastLevel, templateArguments, ImmediateTypeContext.Reference))
            {
                if (!IsLValue(value, out PossibleDiagnostic? lvalueError))
                {
                    error = lvalueError;
                    goto fail;
                }
                else
                {
                    assignedValue = new CompiledGetReference()
                    {
                        Of = value,
                        Location = value.Location,
                        SaveValue = true,
                        Type = new ReferenceType(value.Type),
                    };
                    castLevel = CastLevel.GotReferenceOf;
                    if (subcastLevel < castLevel) castLevel = subcastLevel;
                    return true;
                }
            }
            else
            {
                error = suberror;
            }
        }

        if (value.Type.Is(out ReferenceType? valueRefType))
        {
            if (IsAssignable(valueRefType.To, destination, out PossibleDiagnostic? suberror, out CastLevel subcastLevel, templateArguments, ImmediateTypeContext.None))
            {
                assignedValue = new CompiledDereference()
                {
                    Address = value,
                    Location = value.Location,
                    SaveValue = true,
                    Type = valueRefType.To,
                };
                castLevel = CastLevel.Dereference;
                if (subcastLevel < castLevel) castLevel = subcastLevel;
                return true;
            }
            else
            {
                error = suberror;
            }
        }

        {
            if (value.Type.Is(out FunctionType? sourceFunctionType)
                && destination.Is(out FunctionType? targetFunctionType))
            {
                // TODO wtf

                if (sourceFunctionType.HasClosure && targetFunctionType.HasClosure)
                {
                    castLevel = CastLevel.Assignable;
                    return true;
                }

                if (!sourceFunctionType.HasClosure && !targetFunctionType.HasClosure)
                {
                    castLevel = CastLevel.Assignable;
                    return true;
                }

                if (sourceFunctionType.HasClosure && !targetFunctionType.HasClosure)
                {
                    error = new($"Cannot assign `{sourceFunctionType}` to `{targetFunctionType}` because it would lose it's closure", value);
                    return false;
                }

                if (!sourceFunctionType.HasClosure && targetFunctionType.HasClosure)
                {
                    if (!CompileAllocation(PointerSize, value.Location, out CompiledExpression? allocator))
                    {
                        return false;
                    }
                    assignedValue = new CompiledCast()
                    {
                        TypeExpression = CompiledTypeExpression.CreateAnonymous(targetFunctionType, value.Location),
                        Type = targetFunctionType,
                        Value = value,
                        Allocator = allocator,
                        Location = value.Location,
                        SaveValue = value.SaveValue,
                    };
                    castLevel = CastLevel.EmptyClosuring;
                    return true;
                }
            }
        }

        switch (value)
        {
            case CompiledString stringInstance:
            {
                if (!stringInstance.IsUTF8
                    && destination.Is(out PointerType? pointerType)
                    && pointerType.To.Is(out ArrayType? arrayType)
                    && arrayType.Of.SameAs(PrimitiveTypeKind.U16))
                {
                    if (arrayType.Length is not null)
                    {
                        if (arrayType.Length is null)
                        {
                            error = new($"Cannot assign string literal `{stringInstance.Value}` (length of `{stringInstance.Value.Length}`) to `{destination}` (with a non-constant length)", stringInstance);
                            return false;
                        }

                        if (!arrayType.Length.SameAs(CompiledValue.CreateUnsafe(stringInstance.Value.Length, ArrayLengthType)))
                        {
                            error = new($"Cannot assign string literal `{stringInstance.Value}` (length of `{stringInstance.Value.Length}`) to `{destination}` (length of `{arrayType.Length}`)", stringInstance);
                            return false;
                        }
                    }

                    castLevel = CastLevel.LiteralTypeAdjusting;
                    assignedValue = new CompiledString()
                    {
                        Allocator = stringInstance.Allocator,
                        IsUTF8 = stringInstance.IsUTF8,
                        Location = stringInstance.Location,
                        SaveValue = stringInstance.SaveValue,
                        Type = destination,
                        Value = stringInstance.Value,
                    };
                    return true;
                }

                if (stringInstance.IsUTF8
                    && destination.Is(out pointerType)
                    && pointerType.To.Is(out arrayType)
                    && arrayType.Of.SameAs(PrimitiveTypeKind.U8))
                {
                    int byteCount = Encoding.UTF8.GetByteCount(stringInstance.Value) + 1;

                    if (arrayType.Length is not null)
                    {
                        if (arrayType.Length is null)
                        {
                            error = new($"Cannot assign string literal `{stringInstance.Value}` (length of `{byteCount}`) to `{destination}` (with a non-constant length)", stringInstance);
                            return false;
                        }

                        if (!arrayType.Length.SameAs(CompiledValue.CreateUnsafe(byteCount, ArrayLengthType)))
                        {
                            error = new($"Cannot assign string literal `{stringInstance.Value}` (length of `{byteCount}`) to `{destination}` (length of `{arrayType.Length}`)", stringInstance);
                            return false;
                        }
                    }

                    castLevel = CastLevel.LiteralTypeAdjusting;
                    assignedValue = new CompiledString()
                    {
                        Allocator = stringInstance.Allocator,
                        IsUTF8 = stringInstance.IsUTF8,
                        Location = stringInstance.Location,
                        SaveValue = stringInstance.SaveValue,
                        Type = destination,
                        Value = stringInstance.Value,
                    };
                    return true;
                }

                if (destination.Is(out ArrayType? arrayType1)
                    && value.Type.Is(out PointerType? pointerType1)
                    && pointerType1.To.Is(out ArrayType? arrayType2)
                    && IsAssignable(arrayType1.Of, arrayType2.Of, out _, out _, templateArguments, ImmediateTypeContext.None))
                {
                    castLevel = CastLevel.LiteralTypeAdjusting;
                    assignedValue = new CompiledStackString()
                    {
                        IsUTF8 = arrayType2.Of.SameAs(PrimitiveTypeKind.U8),
                        Value = stringInstance.Value,
                        Type = new ArrayType(arrayType2.Of, new CompiledConstantValue()
                        {
                            Value = CompiledValue.CreateUnsafe(stringInstance.Value.Length + 1, ArrayLengthType),
                            Location = stringInstance.Location,
                            SaveValue = true,
                            Type = ArrayLengthType,
                        }),
                        Location = value.Location,
                        SaveValue = value.SaveValue,
                        IsNullTerminated = true,
                    };
                    return true;
                }

                break;
            }

            case CompiledStackString stackStringInstance:
            {
                if (destination.Is(out ArrayType? destArrayType) && destArrayType.Of.SameAs(PrimitiveTypeKind.U16))
                {
                    if (destArrayType.Length is null)
                    {
                        error = new($"Cannot assign string literal `{stackStringInstance.Value}` (length of `{stackStringInstance.Value.Length}`) to `{destination}` (without length)", stackStringInstance);
                        return false;
                    }

                    if (destArrayType.Length is null)
                    {
                        error = new($"Cannot assign string literal `{stackStringInstance.Value}` (length of `{stackStringInstance.Value.Length}`) to `{destination}` (with a non-constant length)", stackStringInstance);
                        return false;
                    }

                    bool isNullTerminated = false;

                    if (!destArrayType.Length.SameAs(CompiledValue.CreateUnsafe(stackStringInstance.Value.Length, ArrayLengthType)))
                    {
                        if (!destArrayType.Length.SameAs(CompiledValue.CreateUnsafe(stackStringInstance.Value.Length + 1, ArrayLengthType)))
                        {
                            error = new($"Cannot assign string literal `{stackStringInstance.Value}` (length of `{stackStringInstance.Value.Length}`) to `{destination}` (length of `{destArrayType.Length}`)", stackStringInstance);
                            return false;
                        }
                        else
                        {
                            isNullTerminated = true;
                        }
                    }

                    castLevel = CastLevel.LiteralTypeAdjusting;
                    assignedValue = new CompiledStackString()
                    {
                        Value = stackStringInstance.Value,
                        IsNullTerminated = isNullTerminated,
                        IsUTF8 = false,
                        Type = destination,
                        Location = stackStringInstance.Location,
                        SaveValue = stackStringInstance.SaveValue,
                    };
                    return true;
                }

                if (destination.Is(out ArrayType? destArrayType2) && destArrayType2.Of.SameAs(PrimitiveTypeKind.U8))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(stackStringInstance.Value);

                    if (destArrayType2.Length is null)
                    {
                        error = new($"Cannot assign string literal `{stackStringInstance.Value}` (length of `{bytes.Length}`) to `{destination}` (without length)", stackStringInstance);
                        return false;
                    }

                    if (destArrayType2.Length is null)
                    {
                        error = new($"Cannot assign string literal `{stackStringInstance.Value}` (length of `{bytes.Length}`) to `{destination}` (with a non-constant length)", stackStringInstance);
                        return false;
                    }

                    bool isNullTerminated = false;

                    if (!destArrayType2.Length.SameAs(CompiledValue.CreateUnsafe(bytes.Length, ArrayLengthType)))
                    {
                        if (!destArrayType2.Length.SameAs(CompiledValue.CreateUnsafe(bytes.Length + 1, ArrayLengthType)))
                        {
                            error = new($"Cannot assign string literal `{stackStringInstance.Value}` (length of `{bytes.Length}`) to `{destination}` (length of `{destArrayType2.Length}`)", stackStringInstance);
                            return false;
                        }
                        else
                        {
                            isNullTerminated = true;
                        }
                    }

                    castLevel = CastLevel.LiteralTypeAdjusting;
                    assignedValue = new CompiledStackString()
                    {
                        Value = stackStringInstance.Value,
                        IsNullTerminated = isNullTerminated,
                        IsUTF8 = true,
                        Type = destination,
                        Location = stackStringInstance.Location,
                        SaveValue = stackStringInstance.SaveValue,
                    };
                    return true;
                }

                break;
            }

            case CompiledConstantValue constantValue:
            {
                if (constantValue.Value.TryCast(destination, out CompiledValue assignedConstValue))
                {
                    if (constantValue.Type.SameAs(destination))
                    {
                        castLevel = CastLevel.LiteralTypeAdjusting;
                    }
                    else
                    {
                        castLevel = CastLevel.ConstantCasting;
                    }
                    assignedValue = new CompiledConstantValue()
                    {
                        Value = assignedConstValue,
                        Type = destination,
                        Location = value.Location,
                        SaveValue = value.SaveValue,
                    };
                    return true;
                }

                break;
            }

            case CompiledBinaryOperatorCall binaryOperatorCall:
                if (value.Type.SameAs(destination))
                {
                    castLevel = CastLevel.OperatorTypeAdjusting;
                    assignedValue = new CompiledBinaryOperatorCall()
                    {
                        Left = binaryOperatorCall.Left,
                        Right = binaryOperatorCall.Right,
                        Operator = binaryOperatorCall.Operator,
                        Type = destination,
                        SaveValue = binaryOperatorCall.SaveValue,
                        Location = binaryOperatorCall.Location,
                    };
                    return true;
                }
                break;

            case CompiledSizeof sizeOf:
                if (value.Type.SameAs(destination))
                {
                    castLevel = CastLevel.LiteralTypeAdjusting;
                    assignedValue = new CompiledSizeof()
                    {
                        Of = sizeOf.Of,
                        Type = destination,
                        Location = sizeOf.Location,
                        SaveValue = sizeOf.SaveValue,
                    };
                    return true;
                }
                break;

            case CompiledPack pack:
                if (!FindSize(destination, out int destSize, out error, Settings.RuntimeInfo))
                {
                    return false;
                }

                if (!FindSize(pack.Type, out int packSize, out error, Settings.RuntimeInfo))
                {
                    return false;
                }

                if (packSize != destSize)
                {
                    error = new($"Cannot assign pack of size {packSize} bytes to type `{destination}` of size {destSize} bytes", value);
                    return false;
                }

                castLevel = CastLevel.Assignable;
                assignedValue = new CompiledReinterpretation()
                {
                    Value = pack,
                    TypeExpression = CompiledTypeExpression.CreateAnonymous(destination, value),
                    Location = pack.Location,
                    SaveValue = pack.SaveValue,
                    Type = destination,
                };
                return true;

            case CompiledList list:
            {
                if (destination is ArrayType arrayType)
                {
                    castLevel = CastLevel.LiteralTypeAdjusting;
                    List<CompiledExpression> values = new(list.Values.Length);
                    foreach (CompiledExpression item in list.Values)
                    {
                        if (!IsAssignable(item, arrayType.Of, out CompiledExpression assignedItem, out PossibleDiagnostic? itemError, out CastLevel itemCastLevel, templateArguments, ImmediateTypeContext.None))
                        {
                            error = itemError;
                            return false;
                        }

                        if (itemCastLevel < castLevel) castLevel = itemCastLevel;
                        values.Add(assignedItem);
                    }

                    assignedValue = new CompiledList()
                    {
                        Values = values.ToImmutableArray(),
                        Type = destination,
                        Location = list.Location,
                        SaveValue = list.SaveValue,
                    };
                    return true;
                }
                break;
            }

            case CompiledTemplateParameterAccess:
                castLevel = CastLevel.Fine;
                return true;
        }

    fail:

        error = new($"Cannot assign assign value of type `{value.Type}` to `{destination}`", value, error);
        return false;
    }

    public static BitWidth MaxBitWidth(BitWidth a, BitWidth b) => a > b ? a : b;

    #region Initial Value

    static CompiledValue GetInitialValue(PrimitiveTypeKind type) => type switch
    {
        PrimitiveTypeKind.U8 => new CompiledValue(default(byte)),
        PrimitiveTypeKind.I8 => new CompiledValue(default(sbyte)),
        PrimitiveTypeKind.U16 => new CompiledValue(default(ushort)),
        PrimitiveTypeKind.I16 => new CompiledValue(default(short)),
        PrimitiveTypeKind.U32 => new CompiledValue(default(uint)),
        PrimitiveTypeKind.I32 => new CompiledValue(default(int)),
        PrimitiveTypeKind.F32 => new CompiledValue(default(float)),
        _ => throw new UnreachableException($"Type `{type}` can't have value"),
    };

    static bool GetInitialValue(GeneralType type, out CompiledValue value)
    {
        switch (type.FinalValue)
        {
            case UnresolvedTemplateType:
            case StructType:
            case FunctionType:
            case ArrayType:
            case TupleType:
            case AnyType:
            case VoidType:
                value = default;
                return false;
            case PrimitiveType primitiveType:
                value = GetInitialValue(primitiveType.Type);
                return true;
            case PointerType:
                value = new CompiledValue(0);
                return true;
            default: throw new UnreachableException(type.FinalValue.GetType().Name);
        }
    }

    static CompiledValue GetInitialValue(NumericType type, BitWidth bitWidth) => (type, bitWidth) switch
    {
        (NumericType.Float, BitWidth._32) => new CompiledValue(default(float)),
        (NumericType.SignedInteger, BitWidth._8) => new CompiledValue(default(sbyte)),
        (NumericType.SignedInteger, BitWidth._16) => new CompiledValue(default(short)),
        (NumericType.SignedInteger, BitWidth._32) => new CompiledValue(default(int)),
        (NumericType.SignedInteger, BitWidth._64) => new CompiledValue(default(long)),
        (NumericType.UnsignedInteger, BitWidth._8) => new CompiledValue(default(byte)),
        (NumericType.UnsignedInteger, BitWidth._16) => new CompiledValue(default(ushort)),
        (NumericType.UnsignedInteger, BitWidth._32) => new CompiledValue(default(uint)),
        (NumericType.UnsignedInteger, BitWidth._64) => new CompiledValue(default(ulong)),
        _ => throw new UnreachableException($"({type}, {bitWidth})"),
    };

    #endregion

    #region Find Type

    bool GetLiteralType(LiteralType literal, [NotNullWhen(true)] out GeneralType? type, [NotNullWhen(false)] out PossibleDiagnostic? error) => GetUsedBy(literal switch
    {
        LiteralType.Integer => InternalTypes.Integer,
        LiteralType.Float => InternalTypes.Float,
        LiteralType.String => InternalTypes.String,
        LiteralType.Char => InternalTypes.Char,
        _ => throw new UnreachableException(),
    }, out type, out error);

    bool GetUsedBy(string by, [NotNullWhen(true)] out GeneralType? type, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        string? ParseAttribute(AttributeDecorator attribute)
        {
            if (!attribute.TryGetValue(out string? literalTypeName))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Attribute `{attribute.Identifier}` needs one string argument", attribute));
                return default;
            }
            return literalTypeName;
        }

        type = null;
        static DiagnosticRelatedInformationAt GetTypeDefinitionRelatedInfo(GeneralType type) => type switch
        {
            AliasType v => new($"Alias `{v.Definition.Identifier}` defined here", v.Definition.Location),
            EnumType v => new($"Enum `{v.Definition.Identifier}` defined here", v.Definition.Location),
            StructType v => new($"Struct `{v.Struct.Identifier}` defined here", v.Struct.Location),
            _ => throw new UnreachableException(),
        };

        foreach (AliasDefinition aliasDefinition in AliasDefinitions)
        {
            if (aliasDefinition.Attributes.TryGetAttribute(AttributeConstants.InternalType, out AttributeDecorator? attribute))
            {
                if (ParseAttribute(attribute) == by)
                {
                    if (type is not null)
                    {
                        error = new PossibleDiagnostic($"Multiple type definitions marked as an internal type `{by}`", attribute)
                            .WithRelatedInfo(ImmutableArray.Create(
                                new DiagnosticRelatedInformationAt($"Alias `{aliasDefinition.Identifier}` defined here", aliasDefinition.Location),
                                GetTypeDefinitionRelatedInfo(type)
                            ));
                        return false;
                    }

                    CompiledAlias compiled = CompileAlias(aliasDefinition);

                    if (!CompileType(compiled.Value, out GeneralType? aliasValue, out error))
                    {
                        return false;
                    }

                    type = new AliasType(aliasValue, compiled);
                }
            }
        }

        foreach (EnumDefinition enumDefinition in EnumDefinitions)
        {
            if (enumDefinition.Attributes.TryGetAttribute(AttributeConstants.InternalType, out AttributeDecorator? attribute))
            {
                if (ParseAttribute(attribute) == by)
                {
                    if (type is not null)
                    {
                        error = new PossibleDiagnostic($"Multiple type definitions marked as an internal type `{by}`", attribute)
                            .WithRelatedInfo(ImmutableArray.Create(
                                new DiagnosticRelatedInformationAt($"Enum `{enumDefinition.Identifier}` defined here", enumDefinition.Location),
                                GetTypeDefinitionRelatedInfo(type)
                            ));
                        return false;
                    }

                    CompiledEnum compiled = CompileEnum(enumDefinition);

                    type = new EnumType(compiled);
                }
            }
        }

        foreach (StructDefinition structDefinition in StructDefinitions)
        {
            if (structDefinition.Attributes.TryGetAttribute(AttributeConstants.InternalType, out AttributeDecorator? attribute))
            {
                if (ParseAttribute(attribute) == by)
                {
                    if (type is not null)
                    {
                        error = new PossibleDiagnostic($"Multiple type definitions marked as an internal type `{by}`", attribute)
                            .WithRelatedInfo(ImmutableArray.Create(
                                new DiagnosticRelatedInformationAt($"Struct `{structDefinition.Identifier}` defined here", structDefinition.Location),
                                GetTypeDefinitionRelatedInfo(type)
                            ));
                        return false;
                    }

                    CompiledStruct compiled = CompileStruct(structDefinition);

                    type = new StructType(compiled, compiled.File);
                }
            }
        }

        if (type is null)
        {
            error = new PossibleDiagnostic($"No type definition found with attribute `{AttributeConstants.InternalType}`", false, ignoreOnPartialSource: true);
            return false;
        }
        else
        {
            error = null;
            return true;
        }
    }

    void SetPredictedValue(Expression expression, CompiledValue value)
    {
        if (!Frames.Last.IsTemplateInstance) expression.PredictedValue = value;
    }
    TType SetStatementType<TType>(Expression expression, TType type)
        where TType : GeneralType
    {
        if (!Frames.Last.IsTemplateInstance) expression.CompiledType = type;
        return type;
    }

    TType SetStatementType<TType>(TypeInstance expression, TType type)
        where TType : GeneralType
    {
        switch (expression, type)
        {
            case (TypeInstanceFunction v, FunctionType w): SetStatementType(v, w); break;
            case (TypeInstancePointer v, PointerType w): SetStatementType(v, w); break;
            case (TypeInstanceReference v, ReferenceType w): SetStatementType(v, w); break;
            case (TypeInstanceStackArray v, ArrayType w): SetStatementType(v, w); break;
            case (TypeInstanceSimple v, _): SetStatementType(v, type); break;
            default: break;
        }
        return type;
    }
    FunctionType SetStatementType(TypeInstanceFunction expression, FunctionType type)
    {
        if (Frames.Last.IsTemplateInstance) return type;

        expression.CompiledType = type;

        return type;
    }
    PointerType SetStatementType(TypeInstancePointer expression, PointerType type)
    {
        if (Frames.Last.IsTemplateInstance) return type;

        expression.CompiledType = type;

        SetStatementType(expression.To, type.To);

        return type;
    }
    ReferenceType SetStatementType(TypeInstanceReference expression, ReferenceType type)
    {
        if (Frames.Last.IsTemplateInstance) return type;

        expression.CompiledType = type;

        SetStatementType(expression.To, type.To);

        return type;
    }
    ArrayType SetStatementType(TypeInstanceStackArray expression, ArrayType type)
    {
        if (Frames.Last.IsTemplateInstance) return type;

        expression.CompiledType = type;

        SetStatementType(expression.StackArrayOf, type.Of);

        return type;
    }
    TType SetStatementType<TType>(TypeInstanceSimple expression, TType type)
        where TType : GeneralType
    {
        if (Frames.Last.IsTemplateInstance) return type;

        expression.CompiledType = type;

        return type;
    }

    void SetStatementType(TypeInstance expression, CompiledTypeExpression type)
    {
        switch (expression, type)
        {
            case (TypeInstanceFunction v, CompiledFunctionTypeExpression w): SetStatementType(v, w); break;
            case (TypeInstancePointer v, CompiledPointerTypeExpression w): SetStatementType(v, w); break;
            case (TypeInstanceReference v, CompiledReferenceTypeExpression w): SetStatementType(v, w); break;
            case (TypeInstanceStackArray v, CompiledArrayTypeExpression w): SetStatementType(v, w); break;
            case (TypeInstanceSimple v, _): SetStatementType(v, type); break;
            default: break;
        }
    }
    void SetStatementType(TypeInstanceFunction expression, CompiledFunctionTypeExpression type)
    {
        if (Frames.Last.IsTemplateInstance) return;
        expression.CompiledTypeExpression = type;
    }
    void SetStatementType(TypeInstancePointer expression, CompiledPointerTypeExpression type)
    {
        if (Frames.Last.IsTemplateInstance) return;
        expression.CompiledTypeExpression = type;
        SetStatementType(expression.To, type.To);
    }
    void SetStatementType(TypeInstanceReference expression, CompiledReferenceTypeExpression type)
    {
        if (Frames.Last.IsTemplateInstance) return;
        expression.CompiledTypeExpression = type;
        SetStatementType(expression.To, type.To);
    }
    void SetStatementType(TypeInstanceStackArray expression, CompiledArrayTypeExpression type)
    {
        if (Frames.Last.IsTemplateInstance) return;
        expression.CompiledTypeExpression = type;
        SetStatementType(expression.StackArrayOf, type.Of);
    }
    void SetStatementType(TypeInstanceSimple expression, CompiledTypeExpression type)
    {
        if (Frames.Last.IsTemplateInstance) return;
        expression.CompiledTypeExpression = type;
    }

    void TrySetStatementReference<TRef>(Statement statement, TRef? reference) where TRef : class
    {
        if (statement is IReferenceableTo<TRef> v1) SetStatementReference(v1, reference);
        else if (statement is IReferenceableTo<object> v2) SetStatementReference(v2, reference);
    }
    void SetStatementReference<TRef>(IReferenceableTo<TRef> statement, TRef? reference) where TRef : class
    {
        if (!Frames.Last.IsTemplateInstance) statement.Reference = reference;
    }
    //void SetStatementReference(IReferenceableTo statement, object? reference)
    //{
    //    if (!Frames.Last.IsTemplateInstance) statement.Reference = reference;
    //}

    #endregion

    #region Inlining

    public class InlineContext
    {
        public required ImmutableDictionary<string, CompiledArgument> Arguments { get; init; }
        public List<CompiledArgument> InlinedArguments { get; } = new();
        public Dictionary<CompiledVariableDefinition, CompiledVariableDefinition> VariableReplacements { get; } = new();
    }

    static bool Inline(IEnumerable<CompiledArgument> statements, InlineContext context, [NotNullWhen(true)] out ImmutableArray<CompiledArgument> inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = ImmutableArray<CompiledArgument>.Empty;
        ImmutableArray<CompiledArgument>.Builder res = ImmutableArray.CreateBuilder<CompiledArgument>();

        foreach (CompiledArgument statement in statements)
        {
            if (!Inline(statement.Value, context, out CompiledExpression? v, out error)) return false;
            res.Add(new CompiledArgument()
            {
                Value = v,
                Cleanup = new CompiledCleanup()
                {
                    Location = statement.Cleanup.Location,
                    TrashType = statement.Cleanup.TrashType,
                },
                Location = statement.Location,
                SaveValue = statement.SaveValue,
                Type = statement.Type,
            });
        }

        inlined = res.ToImmutable();
        error = null;
        return true;
    }

    public static bool InlineFunction(CompiledBlock _block, InlineContext context, [NotNullWhen(true)] out CompiledStatement? inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        if (_block.Statements.Length == 1)
        {
            if (!Inline(_block.Statements[0], context, out inlined, out error))
            { return false; }
        }
        else
        {
            if (!Inline(_block, context, out inlined, out error))
            { return false; }
        }

        if (inlined is CompiledReturn compiledReturn &&
            compiledReturn.Value is not null)
        { inlined = compiledReturn.Value; }

        return true;
    }

    static bool Inline(CompiledTypeExpression statement, InlineContext context, out CompiledTypeExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        switch (statement)
        {
            case CompiledAliasTypeExpression v:
                inlined = v;
                break;
            case CompiledEnumTypeExpression v:
                inlined = v;
                break;
            case CompiledArrayTypeExpression v:
                if (!Inline(v.Of, context, out CompiledTypeExpression? ofInlined, out error)) return false;
                if (!Inline(v.Length, context, out CompiledExpression? lengthInlined, out error)) return false;
                inlined = new CompiledArrayTypeExpression(ofInlined, lengthInlined, v.Location);
                break;
            case CompiledAnyTypeExpression v:
                inlined = v;
                break;
            case CompiledVoidTypeExpression v:
                inlined = v;
                break;
            case CompiledPrimitiveTypeExpression v:
                inlined = v;
                break;
            case CompiledFunctionTypeExpression v:
                CompiledTypeExpression[] parameters = new CompiledTypeExpression[v.Parameters.Length];
                if (!Inline(v.ReturnType, context, out CompiledTypeExpression? returnTypeInlined, out error)) return false;
                for (int i = 0; i < v.Parameters.Length; i++)
                {
                    if (!Inline(v.Parameters[i], context, out parameters[i], out error)) return false;
                }
                inlined = new CompiledFunctionTypeExpression(returnTypeInlined, parameters.AsImmutableUnsafe(), v.HasClosure, v.Location);
                break;
            case CompiledUnresolvedTemplateTypeExpression v:
                inlined = v;
                break;
            case CompiledPointerTypeExpression v:
                if (!Inline(v.To, context, out CompiledTypeExpression? toInlined, out error)) return false;
                inlined = new CompiledPointerTypeExpression(toInlined, v.Location);
                break;
            case CompiledReferenceTypeExpression v:
                if (!Inline(v.To, context, out CompiledTypeExpression? toInlined2, out error)) return false;
                inlined = new CompiledReferenceTypeExpression(toInlined2, v.Location);
                break;
            case CompiledStructTypeExpression v:
                Dictionary<string, CompiledTemplateArgument> templateArguments = new(v.TemplateArguments.Count);
                foreach (KeyValuePair<string, CompiledTemplateArgument> i in v.TemplateArguments)
                {
                    throw new NotImplementedException();
                    //if (!Inline(i.Value, context, out CompiledTypeExpression? iInlined, out error)) return false;
                    //templateArguments[i.Key] = iInlined;
                }
                inlined = new CompiledStructTypeExpression(v.Struct, v.File, templateArguments.ToImmutableDictionary(), v.Location);
                break;
            default: throw new UnreachableException();
        }

        if (inlined.Equals(statement)) inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledSizeof statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Of, context, out CompiledTypeExpression? inlinedOf, out error)) return false;
        inlined = new CompiledSizeof()
        {
            Of = inlinedOf,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
            Type = statement.Type,
        };
        return true;
    }
    static bool Inline(CompiledBinaryOperatorCall statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Left, context, out CompiledExpression? inlinedLeft, out error)) return false;
        if (!Inline(statement.Right, context, out CompiledExpression? inlinedRight, out error)) return false;

        inlined = new CompiledBinaryOperatorCall()
        {
            Left = inlinedLeft,
            Right = inlinedRight,
            Operator = statement.Operator,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledUnaryOperatorCall statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Expression, context, out CompiledExpression? inlinedLeft, out error)) return false;

        inlined = new CompiledUnaryOperatorCall()
        {
            Expression = inlinedLeft,
            Operator = statement.Operator,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledConstantValue statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledRegisterAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledExpressionVariableAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledVariableAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!context.VariableReplacements.TryGetValue(statement.Variable, out CompiledVariableDefinition? replacedVariable))
        {
            if (statement.Variable.IsGlobal)
            {
                replacedVariable = statement.Variable;
            }
            else
            {
                error = DiagnosticAt.Error($"Variable `{statement.Variable.Identifier}` not found to inline", statement);
                return false;
            }
        }

        inlined = new CompiledVariableAccess()
        {
            Variable = replacedVariable,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        error = null;
        return true;
    }
    static bool Inline(CompiledParameterAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (context.Arguments.TryGetValue(statement.Parameter.Identifier, out CompiledArgument? inlinedArgument))
        {
            if (inlinedArgument.Cleanup.Deallocator is not null ||
                inlinedArgument.Cleanup.Deinitializer is not null)
            {
                error = DiagnosticAt.Error($"Argument cleanup is not empty", statement, false);
                return false;
            }

            context.InlinedArguments.Add(inlinedArgument);
            inlined = inlinedArgument.Value;
            error = null;
            return true;
        }

        error = DiagnosticAt.Error($"Variable `{statement.Parameter.Identifier}` not found to inline", statement);
        return false;
    }
    static bool Inline(CompiledFunctionReference statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledLabelReference statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledFieldAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Object, context, out CompiledExpression? inlinedObject, out error)) return false;

        while (inlinedObject is CompiledGetReference addressGetter)
        { inlinedObject = addressGetter.Of; }

        inlined = new CompiledFieldAccess()
        {
            Object = inlinedObject,
            Field = statement.Field,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledElementAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Base, context, out CompiledExpression? inlinedBase, out error)) return false;
        if (!Inline(statement.Index, context, out CompiledExpression? inlinedIndex, out error)) return false;

        inlined = new CompiledElementAccess()
        {
            Base = inlinedBase,
            Index = inlinedIndex,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledGetReference statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Of, context, out CompiledExpression? inlinedOf, out error)) return false;

        inlined = new CompiledGetReference()
        {
            Of = inlinedOf,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledDereference statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Address, context, out CompiledExpression? inlinedTo, out error)) return false;

        inlined = new CompiledDereference()
        {
            Address = inlinedTo,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledPack statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        ImmutableArray<CompiledExpression>.Builder result = ImmutableArray.CreateBuilder<CompiledExpression>(statement.Values.Length);
        foreach (CompiledExpression item in statement.Values)
        {
            if (!Inline(item, context, out CompiledExpression? inlinedItem, out error)) return false;
            result.Add(inlinedItem);
        }
        inlined = new CompiledPack()
        {
            Values = result.MoveToImmutable(),
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        error = null;
        return true;
    }
    static bool Inline(CompiledList statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        ImmutableArray<CompiledExpression>.Builder result = ImmutableArray.CreateBuilder<CompiledExpression>(statement.Values.Length);
        foreach (CompiledExpression item in statement.Values)
        {
            if (!Inline(item, context, out CompiledExpression? inlinedItem, out error)) return false;
            result.Add(inlinedItem);
        }
        inlined = new CompiledList()
        {
            Values = result.MoveToImmutable(),
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        error = null;
        return true;
    }
    static bool Inline(CompiledInitializationItem statement, InlineContext context, out CompiledInitializationItem inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        throw new NotImplementedException();
    }
    static bool Inline(ImmutableArray<CompiledInitializationItem> statement, InlineContext context, out ImmutableArray<CompiledInitializationItem> inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        ImmutableArray<CompiledInitializationItem>.Builder result = ImmutableArray.CreateBuilder<CompiledInitializationItem>(statement.Length);
        foreach (CompiledInitializationItem item in statement)
        {
            if (!Inline(item, context, out CompiledInitializationItem? inlinedItem, out error)) return false;
            result.Add(inlinedItem);
        }
        inlined = result.MoveToImmutable();
        error = null;
        return true;
    }
    static bool Inline(CompiledStackAllocation statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.TypeExpression, context, out CompiledTypeExpression? inlinedType, out error)) return false;
        if (!Inline(statement.Initialization, context, out ImmutableArray<CompiledInitializationItem> inlniedInitialization, out error)) return false;

        inlined = new CompiledStackAllocation()
        {
            TypeExpression = inlinedType,
            Type = statement.Type,
            Initialization = inlniedInitialization,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledConstructorCall statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Object, context, out CompiledExpression? inlinedObject, out error)) return false;
        if (!Inline(statement.Arguments, context, out ImmutableArray<CompiledArgument> inlinedArguments, out error)) return false;
        if (!Inline(statement.Initialization, context, out ImmutableArray<CompiledInitializationItem> inlniedInitialization, out error)) return false;

        inlined = new CompiledConstructorCall()
        {
            Object = inlinedObject,
            Arguments = inlinedArguments,
            Initialization = inlniedInitialization,
            Function = statement.Function,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledCast statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;
        if (!Inline(statement.TypeExpression, context, out CompiledTypeExpression? inlinedType, out error)) return false;

        inlined = new CompiledReinterpretation()
        {
            Value = inlinedValue,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
            Type = statement.Type,
            TypeExpression = inlinedType,
        };
        return true;
    }
    static bool Inline(CompiledReinterpretation statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;
        if (!Inline(statement.TypeExpression, context, out CompiledTypeExpression? inlinedType, out error)) return false;

        inlined = new CompiledReinterpretation()
        {
            Value = inlinedValue,
            TypeExpression = inlinedType,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
            Type = statement.Type,
        };
        return true;
    }
    static bool Inline(CompiledRuntimeCall statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Arguments, context, out ImmutableArray<CompiledArgument> inlinedArguments, out error)) return false;
        if (!Inline(statement.Function, context, out CompiledExpression? inlinedFunction, out error)) return false;

        inlined = new CompiledRuntimeCall()
        {
            Function = inlinedFunction,
            Arguments = inlinedArguments,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
            Type = statement.Type,
        };
        return true;
    }
    static bool Inline(CompiledFunctionCall statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Arguments, context, out ImmutableArray<CompiledArgument> inlinedArguments, out error)) return false;

        inlined = new CompiledFunctionCall()
        {
            Function = statement.Function,
            Arguments = inlinedArguments,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
            Type = statement.Type,
        };
        return true;
    }
    static bool Inline(CompiledExternalFunctionCall statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Arguments, context, out ImmutableArray<CompiledArgument> inlinedArguments, out error)) return false;

        inlined = new CompiledExternalFunctionCall()
        {
            Declaration = statement.Declaration,
            Function = statement.Function,
            Arguments = inlinedArguments,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
            Type = statement.Type,
        };
        return true;
    }
    static bool Inline(CompiledDummyExpression statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Statement, context, out CompiledStatement? inlinedStatement, out error)) return false;

        inlined = new CompiledDummyExpression()
        {
            Statement = inlinedStatement,
            Type = statement.Type,
            Location = statement.Location,
            SaveValue = statement.SaveValue,
        };
        return true;
    }
    static bool Inline(CompiledString statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledStackString statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledVariableDefinition statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.InitialValue, context, out CompiledExpression? inlinedValue, out error)) return false;
        if (!Inline(statement.TypeExpression, context, out CompiledTypeExpression? inlinedType, out error)) return false;

        CompiledVariableDefinition _inlined = new()
        {
            InitialValue = inlinedValue,
            TypeExpression = inlinedType,
            Definition = statement.Definition,
            Cleanup = statement.Cleanup,
            Identifier = statement.Identifier,
            IsGlobal = statement.IsGlobal,
            Type = statement.Type,
            Location = statement.Location,
        };
        context.VariableReplacements[statement] = _inlined;
        inlined = _inlined;
        return true;
    }
    static bool Inline(CompiledReturn statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;

        inlined = new CompiledReturn()
        {
            Value = inlinedValue,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledCrash statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;

        inlined = new CompiledCrash()
        {
            Value = inlinedValue,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledBreak statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledContinue statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledDelete statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;

        inlined = new CompiledDelete()
        {
            Value = inlinedValue,
            Cleanup = statement.Cleanup,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledGoto statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;

        inlined = new CompiledGoto()
        {
            Value = inlinedValue,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledSetter statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Value, context, out CompiledExpression? inlinedValue, out error)) return false;
        if (!Inline(statement.Target, context, out CompiledStatement? target, out error)) return false;

        if (target is not CompiledAccessExpression accessExpression)
        {
            error = DiagnosticAt.Error($"Invalid expression", target, false);
            return false;
        }

        inlined = new CompiledSetter()
        {
            Value = inlinedValue,
            Target = accessExpression,
            IsCompoundAssignment = statement.IsCompoundAssignment,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledWhileLoop statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Condition, context, out CompiledExpression? inlinedCondition, out error)) return false;
        if (!Inline(statement.Body, context, out CompiledStatement? inlinedBody, out error)) return false;

        inlined = new CompiledWhileLoop()
        {
            Condition = inlinedCondition,
            Body = inlinedBody,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledForLoop statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        CompiledStatement? inlinedVariableDeclaration = null;
        if (statement.Initialization is not null && !Inline(statement.Initialization, context, out inlinedVariableDeclaration, out error)) return false;
        if (!Inline(statement.Condition, context, out CompiledExpression? inlinedCondition, out error)) return false;
        if (!Inline(statement.Step, context, out CompiledStatement? inlinedExpression, out error)) return false;
        if (!Inline(statement.Body, context, out CompiledStatement? inlinedBody, out error)) return false;

        inlined = new CompiledForLoop()
        {
            Initialization = inlinedVariableDeclaration,
            Condition = inlinedCondition,
            Step = inlinedExpression,
            Body = inlinedBody,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledIf statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Condition, context, out CompiledExpression? inlinedCondition, out error)) return false;
        if (!Inline(statement.Body, context, out CompiledStatement? inlinedBody, out error)) return false;
        if (!Inline(statement.Next, context, out CompiledStatement? inlinedNext, out error)) return false;

        inlined = new CompiledIf()
        {
            Condition = inlinedCondition,
            Body = inlinedBody,
            Next = inlinedNext switch
            {
                CompiledBranch v => v,
                null => null,
                _ => new CompiledElse()
                {
                    Body = inlinedNext,
                    Location = inlinedNext.Location,
                },
            },
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledElse statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        if (!Inline(statement.Body, context, out CompiledStatement? inlinedBody, out error)) return false;

        inlined = new CompiledElse()
        {
            Body = inlinedBody,
            Location = statement.Location,
        };
        return true;
    }
    static bool Inline(CompiledBlock statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;

        ImmutableArray<CompiledStatement>.Builder statements = ImmutableArray.CreateBuilder<CompiledStatement>(statement.Statements.Length);
        foreach (CompiledStatement v in statement.Statements)
        {
            if (!Inline(v, context, out CompiledStatement? inlinedStatement, out error))
            { return false; }

            statements.Add(inlinedStatement);

            if (v is CompiledReturn)
            { break; }
        }

        inlined = new CompiledBlock()
        {
            Statements = statements.DrainToImmutable(),
            Location = statement.Location,
        };
        error = null;
        return true;
    }
    static bool Inline(CompiledLabelDeclaration statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledEmptyStatement statement, InlineContext context, out CompiledStatement inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }
    static bool Inline(CompiledCompilerVariableAccess statement, InlineContext context, out CompiledExpression inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        inlined = statement;
        error = null;
        return true;
    }

    static bool Inline(CompiledStatement? statement, InlineContext context, [NotNullIfNotNull(nameof(statement))] out CompiledStatement? inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        if (statement is null)
        {
            inlined = null;
            error = null;
            return true;
        }

        switch (statement)
        {
            case CompiledVariableDefinition v: return Inline(v, context, out inlined, out error);
            case CompiledReturn v: return Inline(v, context, out inlined, out error);
            case CompiledCrash v: return Inline(v, context, out inlined, out error);
            case CompiledBreak v: return Inline(v, context, out inlined, out error);
            case CompiledContinue v: return Inline(v, context, out inlined, out error);
            case CompiledDelete v: return Inline(v, context, out inlined, out error);
            case CompiledGoto v: return Inline(v, context, out inlined, out error);
            case CompiledSetter v: return Inline(v, context, out inlined, out error);
            case CompiledWhileLoop v: return Inline(v, context, out inlined, out error);
            case CompiledForLoop v: return Inline(v, context, out inlined, out error);
            case CompiledIf v: return Inline(v, context, out inlined, out error);
            case CompiledElse v: return Inline(v, context, out inlined, out error);
            case CompiledBlock v: return Inline(v, context, out inlined, out error);
            case CompiledLabelDeclaration v: return Inline(v, context, out inlined, out error);
            case CompiledEmptyStatement v: return Inline(v, context, out inlined, out error);
            case CompiledExpression v:
                if (Inline(v, context, out CompiledExpression inlinedWithValue, out error))
                {
                    inlined = inlinedWithValue;
                    return true;
                }
                else
                {
                    inlined = inlinedWithValue;
                    return false;
                }
            default: throw new UnreachableException(statement.GetType().Name);
        }
    }
    static bool Inline(CompiledExpression? statement, InlineContext context, [NotNullIfNotNull(nameof(statement))] out CompiledExpression? inlined, [NotNullWhen(false)] out DiagnosticAt? error)
    {
        if (statement is null)
        {
            inlined = null;
            error = null;
            return true;
        }

        return statement switch
        {
            CompiledSizeof v => Inline(v, context, out inlined, out error),
            CompiledBinaryOperatorCall v => Inline(v, context, out inlined, out error),
            CompiledUnaryOperatorCall v => Inline(v, context, out inlined, out error),
            CompiledConstantValue v => Inline(v, context, out inlined, out error),
            CompiledRegisterAccess v => Inline(v, context, out inlined, out error),
            CompiledVariableAccess v => Inline(v, context, out inlined, out error),
            CompiledExpressionVariableAccess v => Inline(v, context, out inlined, out error),
            CompiledParameterAccess v => Inline(v, context, out inlined, out error),
            CompiledFunctionReference v => Inline(v, context, out inlined, out error),
            CompiledLabelReference v => Inline(v, context, out inlined, out error),
            CompiledFieldAccess v => Inline(v, context, out inlined, out error),
            CompiledElementAccess v => Inline(v, context, out inlined, out error),
            CompiledGetReference v => Inline(v, context, out inlined, out error),
            CompiledDereference v => Inline(v, context, out inlined, out error),
            CompiledStackAllocation v => Inline(v, context, out inlined, out error),
            CompiledConstructorCall v => Inline(v, context, out inlined, out error),
            CompiledCast v => Inline(v, context, out inlined, out error),
            CompiledReinterpretation v => Inline(v, context, out inlined, out error),
            CompiledRuntimeCall v => Inline(v, context, out inlined, out error),
            CompiledFunctionCall v => Inline(v, context, out inlined, out error),
            CompiledExternalFunctionCall v => Inline(v, context, out inlined, out error),
            CompiledDummyExpression v => Inline(v, context, out inlined, out error),
            CompiledString v => Inline(v, context, out inlined, out error),
            CompiledStackString v => Inline(v, context, out inlined, out error),
            CompiledCompilerVariableAccess v => Inline(v, context, out inlined, out error),
            CompiledPack v => Inline(v, context, out inlined, out error),
            CompiledList v => Inline(v, context, out inlined, out error),

            _ => throw new UnreachableException(statement.GetType().Name),
        };
    }

    #endregion

    #region Control Flow Usage

    [Flags]
    public enum ControlFlowUsage
    {
        None = 0x0,
        Return = 0x1,
        ConditionalReturn = 0x2,
        Break = 0x4,
        Continue = 0x8,
    }

    static ControlFlowUsage FindControlFlowUsage(IEnumerable<Statement> statements, bool inDepth = false)
    {
        ControlFlowUsage result = ControlFlowUsage.None;
        foreach (Statement statement in statements)
        { result |= FindControlFlowUsage(statement, inDepth); }
        return result;
    }
    static ControlFlowUsage FindControlFlowUsage(Statement? statement, bool inDepth = false) => statement switch
    {
        Block v => FindControlFlowUsage(v.Statements, true),
        KeywordCallStatement v => FindControlFlowUsage(v, inDepth),
        WhileLoopStatement v => FindControlFlowUsage(v.Body, true),
        ForLoopStatement v => FindControlFlowUsage(v.Body, true),
        IfBranchStatement v => FindControlFlowUsage(v.Body, true) | FindControlFlowUsage(v.Else, true),
        ElseBranchStatement v => FindControlFlowUsage(v.Body, true),

        SimpleAssignmentStatement => ControlFlowUsage.None,
        VariableDefinition => ControlFlowUsage.None,
        AnyCallExpression => ControlFlowUsage.None,
        ShortOperatorCall => ControlFlowUsage.None,
        CompoundAssignmentStatement => ControlFlowUsage.None,
        BinaryOperatorCallExpression => ControlFlowUsage.None,
        IdentifierExpression => ControlFlowUsage.None,
        TemplateIdentifierInstanceExpression => ControlFlowUsage.None,
        ConstructorCallExpression => ControlFlowUsage.None,
        FieldExpression => ControlFlowUsage.None,
        EmptyStatement => ControlFlowUsage.None,
        null => ControlFlowUsage.None,

        _ => throw new UnreachableException(statement.GetType().Name),
    };
    static ControlFlowUsage FindControlFlowUsage(KeywordCallStatement statement, bool inDepth = false)
    {
        switch (statement.Keyword.Content)
        {
            case StatementKeywords.Return:
            {
                if (inDepth) return ControlFlowUsage.ConditionalReturn;
                else return ControlFlowUsage.Return;
            }

            case StatementKeywords.Break:
            {
                return ControlFlowUsage.Break;
            }

            case StatementKeywords.Continue:
            {
                return ControlFlowUsage.Continue;
            }

            case StatementKeywords.Delete:
            case StatementKeywords.Crash:
                return ControlFlowUsage.None;

            default: throw new UnreachableException(statement.Keyword.Content);
        }
    }

    public static ControlFlowUsage FindControlFlowUsage(IEnumerable<CompiledStatement> statements, bool inDepth = false)
    {
        ControlFlowUsage result = ControlFlowUsage.None;
        foreach (CompiledStatement statement in statements)
        { result |= FindControlFlowUsage(statement, inDepth); }
        return result;
    }
    public static ControlFlowUsage FindControlFlowUsage(CompiledStatement statement, bool inDepth = false) => statement switch
    {
        CompiledBlock v => FindControlFlowUsage(v.Statements, true),
        CompiledReturn => inDepth ? ControlFlowUsage.ConditionalReturn : ControlFlowUsage.Return,
        CompiledBreak => ControlFlowUsage.Break,
        CompiledContinue => ControlFlowUsage.Continue,
        CompiledWhileLoop v => FindControlFlowUsage(v.Body, true),
        CompiledForLoop v => FindControlFlowUsage(v.Body, true),
        CompiledIf v => FindControlFlowUsage(v.Body, true) | (v.Next is null ? ControlFlowUsage.None : FindControlFlowUsage(v.Next, true)),
        CompiledElse v => FindControlFlowUsage(v.Body, true),

        _ => ControlFlowUsage.None,
    };

    #endregion

    #region Compile Time Evaluation

    static bool TryComputeUnaryOperator(string @operator, CompiledValue left, [NotNullWhen(true)] out CompiledValue result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        // todo: wtf
        error = null;
        result = @operator switch
        {
            UnaryOperatorCallExpression.LogicalNOT => !left,
            UnaryOperatorCallExpression.BinaryNOT => ~left,
            UnaryOperatorCallExpression.UnaryPlus => +left,
            UnaryOperatorCallExpression.UnaryMinus => -left,

            _ => throw new UnreachableException(@operator),
        };
        return true;
    }
    static bool TryComputeBinaryOperator(string @operator, CompiledValue left, CompiledValue right, [NotNullWhen(true)] out CompiledValue result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        // todo: wtf
        try
        {
            error = null;
            result = @operator switch
            {
                BinaryOperatorCallExpression.Addition => left + right,
                BinaryOperatorCallExpression.Subtraction => left - right,
                BinaryOperatorCallExpression.Multiplication => left * right,
                BinaryOperatorCallExpression.Division => left / right,
                BinaryOperatorCallExpression.Modulo => left % right,

                BinaryOperatorCallExpression.LogicalAND => new CompiledValue((bool)left && (bool)right),
                BinaryOperatorCallExpression.LogicalOR => new CompiledValue((bool)left || (bool)right),

                BinaryOperatorCallExpression.BitwiseAND => left & right,
                BinaryOperatorCallExpression.BitwiseOR => left | right,
                BinaryOperatorCallExpression.BitwiseXOR => left ^ right,

                BinaryOperatorCallExpression.BitshiftLeft => left << right,
                BinaryOperatorCallExpression.BitshiftRight => left >> right,

                BinaryOperatorCallExpression.CompLT => new CompiledValue(left < right),
                BinaryOperatorCallExpression.CompGT => new CompiledValue(left > right),
                BinaryOperatorCallExpression.CompEQ => new CompiledValue(left == right),
                BinaryOperatorCallExpression.CompNEQ => new CompiledValue(left != right),
                BinaryOperatorCallExpression.CompLEQ => new CompiledValue(left <= right),
                BinaryOperatorCallExpression.CompGEQ => new CompiledValue(left >= right),

                _ => throw new UnreachableException(@operator),
            };
            return true;
        }
        catch (Exception)
        {
            if (left.Type != right.Type)
            {
                result = default;
                error = new PossibleDiagnostic($"Can do {@operator} operator to type {left.Type} and {right.Type}");
                return false;
            }
            throw;
        }
    }

    static bool TryComputeSimple(LiteralExpression literal, out CompiledValue value)
    {
        switch (literal)
        {
            case IntLiteralExpression intLiteral:
                value = new CompiledValue(intLiteral.Value);
                return true;
            case FloatLiteralExpression floatLiteral:
                value = new CompiledValue(floatLiteral.Value);
                return true;
            case CharLiteralExpression charLiteral:
                value = new CompiledValue(charLiteral.Value);
                return true;
            case StringLiteralExpression:
            default:
                value = CompiledValue.Null;
                return false;
        }
    }
    static bool TryComputeSimple(BinaryOperatorCallExpression @operator, out CompiledValue value)
    {
        value = CompiledValue.Null;

        if (!TryComputeSimple(@operator.Left, out CompiledValue leftValue))
        { return false; }

        if (TryComputeSimple(@operator.Right, out CompiledValue rightValue) &&
            TryComputeBinaryOperator(@operator.Operator.Content, leftValue, rightValue, out value, out _))
        { return true; }

        switch (@operator.Operator.Content)
        {
            case "&&":
            {
                if (!leftValue)
                {
                    value = new CompiledValue(false);
                    return true;
                }
                break;
            }
            case "||":
            {
                if (leftValue)
                {
                    value = new CompiledValue(true);
                    return true;
                }
                break;
            }
            default: return false;
        }

        value = leftValue;
        return true;
    }
    static bool TryComputeSimple(UnaryOperatorCallExpression @operator, out CompiledValue value)
    {
        value = CompiledValue.Null;
        return TryComputeSimple(@operator.Expression, out CompiledValue leftValue)
            && TryComputeUnaryOperator(@operator.Operator.Content, leftValue, out value, out _);
    }
    static bool TryComputeSimple(IndexCallExpression indexCall, out CompiledValue value)
    {
        if (indexCall.Object is StringLiteralExpression literal &&
            TryComputeSimple(indexCall.Index, out CompiledValue indexValue))
        {
            int index = (int)indexValue;
            if (index >= 0 && index <= literal.Value.Length)
            {
                value = new CompiledValue(index == literal.Value.Length ? '\0' : literal.Value[index]);
                return true;
            }
        }

        value = CompiledValue.Null;
        return false;
    }
    public static bool TryComputeSimple(ArgumentExpression statement, out CompiledValue value)
    {
        return TryComputeSimple(statement.Value, out value);
    }
    public static bool TryComputeSimple(Expression? statement, out CompiledValue value)
    {
        value = CompiledValue.Null;
        return statement switch
        {
            LiteralExpression v => TryComputeSimple(v, out value),
            BinaryOperatorCallExpression v => TryComputeSimple(v, out value),
            UnaryOperatorCallExpression v => TryComputeSimple(v, out value),
            IndexCallExpression v => TryComputeSimple(v, out value),
            ArgumentExpression v => TryComputeSimple(v, out value),
            _ => false,
        };
    }

    abstract class RuntimeStatement2 :
        IPositioned,
        IInFile,
        ILocated
    {
        public abstract Position Position { get; }
        public abstract Uri File { get; }

        public Location Location => new(Position, File);
    }

    abstract class RuntimeStatement2<TOriginal> : RuntimeStatement2
        where TOriginal : CompiledStatement
    {
        public TOriginal Original { get; }

        public override Position Position => Original.Location.Position;

        protected RuntimeStatement2(TOriginal original)
        {
            Original = original;
        }
    }

    class RuntimeFunctionCall2 : RuntimeStatement2<CompiledExternalFunctionCall>
    {
        public ImmutableArray<CompiledValue> Parameters { get; }
        public override Uri File => Original.Location.File;

        public RuntimeFunctionCall2(ImmutableArray<CompiledValue> parameters, CompiledExternalFunctionCall original) : base(original)
        {
            Parameters = parameters;
        }
    }

    class EvaluationScope
    {
        public readonly Dictionary<CompiledVariableDefinition, CompiledValue> Variables = new();
    }

    class EvaluationFrame
    {
        public readonly CompiledFunction Function;
        public CompiledValue? ReturnValue;
        public readonly Dictionary<string, CompiledValue> Parameters = new();
        public readonly Stack<EvaluationScope> Scopes = new();

        public EvaluationFrame(CompiledFunction function) => Function = function;
    }

    class EvaluationContext
    {
        public readonly Stack<EvaluationFrame> Frames;

        public readonly List<RuntimeStatement2> RuntimeStatements;

        public bool IsReturning;
        public bool IsBreaking;

        public static EvaluationContext Empty => new();

        public EvaluationContext()
        {
            Frames = new();
            RuntimeStatements = new();
        }

        public bool TryGetVariable(CompiledVariableDefinition name, out CompiledValue value)
        {
            value = default;

            if (Frames.LastOrDefault is null)
            { return false; }

            foreach (EvaluationScope scope in Frames.LastOrDefault.Scopes)
            {
                if (!scope.Variables.TryGetValue(name, out value)) continue;
                return true;
            }

            return false;
        }

        public bool TryGetParameter(string name, out CompiledValue value)
        {
            value = default;

            if (Frames.LastOrDefault is null)
            { return false; }

            return Frames.LastOrDefault.Parameters.TryGetValue(name, out value);
        }

        public bool TrySetVariable(CompiledVariableDefinition name, CompiledValue value)
        {
            if (Frames.LastOrDefault is null)
            { return false; }

            foreach (EvaluationScope scope in Frames.LastOrDefault.Scopes)
            {
                if (!scope.Variables.ContainsKey(name)) continue;
                scope.Variables[name] = value;
                return true;
            }

            return false;
        }

        public bool TrySetParameter(string name, CompiledValue value)
        {
            if (Frames.LastOrDefault is null)
            { return false; }

            if (Frames.LastOrDefault.Parameters.ContainsKey(name))
            { return false; }

            Frames.LastOrDefault.Parameters[name] = value;
            return true;
        }

        public void PushScope()
        {
            if (Frames.LastOrDefault is null) return;
            Frames.LastOrDefault.Scopes.Push(new());
        }

        public void PopScope()
        {
            if (Frames.LastOrDefault is null) return;
            Frames.LastOrDefault.Scopes.Pop();
        }
    }

    bool TryCompute(CompiledDereference pointer, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (pointer.Address is CompiledGetReference addressGetter)
        { return TryCompute(addressGetter.Of, context, out value, out error); }

        value = CompiledValue.Null;
        error = new PossibleDiagnostic($"Cannot compute runtime references", pointer);
        return false;
    }
    bool TryCompute(CompiledBinaryOperatorCall @operator, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!TryCompute(@operator.Left, context, out CompiledValue leftValue, out error))
        {
            value = CompiledValue.Null;
            return false;
        }

        string op = @operator.Operator;

        if (TryCompute(@operator.Right, context, out CompiledValue rightValue, out error) &&
            TryComputeBinaryOperator(op, leftValue, rightValue, out value, out error))
        {
            return true;
        }

        error ??= error?.Populated(@operator);

        switch (op)
        {
            case "&&":
            {
                if (!(bool)leftValue)
                {
                    value = new CompiledValue(false);
                    return true;
                }
                break;
            }
            case "||":
            {
                if ((bool)leftValue)
                {
                    value = new CompiledValue(true);
                    return true;
                }
                break;
            }
            default:
                value = CompiledValue.Null;
                error ??= new PossibleDiagnostic($"Cannot compute this", @operator);
                return false;
        }

        value = leftValue;
        return true;
    }
    bool TryCompute(CompiledUnaryOperatorCall @operator, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (TryCompute(@operator.Expression, context, out CompiledValue leftValue, out error)
            && TryComputeUnaryOperator(@operator.Operator, leftValue, out value, out error))
        {
            return true;
        }

        value = CompiledValue.Null;
        error = error.Populated(@operator);
        return false;
    }
    bool TryCompute(CompiledConstantValue literal, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = literal.Value;
        error = null;
        return true;
    }
    bool TryCompute(CompiledFunctionCall functionCall, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = CompiledValue.Null;
        error = null;

        if (!TryCompute(functionCall.Arguments, context, out ImmutableArray<CompiledValue> parameters, out error))
        {
            return false;
        }

        if (functionCall.Function.Template is IExternalFunctionDefinition externalFunctionDefinition &&
            externalFunctionDefinition.ExternalFunctionName is not null)
        {
            Debugger.Break();
            error = new PossibleDiagnostic($"meow :3", functionCall);
            return false;
        }

        CompiledFunction? found = GeneratedFunctions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, functionCall.Function.Template) && TemplateArgumentsEquals(v.TemplateArguments, functionCall.Function.TemplateArguments));

        if (found is null)
        {
            error = new PossibleDiagnostic($"Function {functionCall.Function.Template.ToReadable()} wasn't generated (for whatever reason idk meow :3)", functionCall);
            return false;
        }

        if (!TryEvaluate(found, parameters, context, out CompiledValue? returnValue, out ImmutableArray<RuntimeStatement2> runtimeStatements, out error))
        {
            error = new PossibleDiagnostic($"Couldn't evaluate the function body", functionCall, error);
            return false;
        }

        if (!returnValue.HasValue)
        {
            error = new PossibleDiagnostic($"Function `{found}` didn't return anything", functionCall);
            return false;
        }

        if (runtimeStatements.Length > 0)
        {
            error = new PossibleDiagnostic($"Function `{found}` contains runtime statements", functionCall);
            return false;
        }

        value = returnValue.Value;
        return true;
    }
    bool TryCompute(CompiledSizeof functionCall, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!FindSize(functionCall.Of, out int size, out error, Settings.RuntimeInfo))
        {
            value = CompiledValue.Null;
            error = error.Populated(functionCall);
            return false;
        }

        value = new CompiledValue(size);
        error = null;
        return true;
    }
    bool TryCompute(CompiledVariableAccess identifier, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!context.TryGetVariable(identifier.Variable, out value))
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"Variable `{identifier.Variable.Identifier}` not found", identifier, isTellingNothing: true);
            return false;
        }

        error = null;
        return true;
    }
    bool TryCompute(CompiledParameterAccess identifier, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!context.TryGetParameter(identifier.Parameter.Identifier, out value))
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"Parameter `{identifier.Parameter.Identifier}` not found", identifier, isTellingNothing: true);
            return false;
        }

        error = null;
        return true;
    }
    bool TryCompute(CompiledReinterpretation typeCast, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!TryCompute(typeCast.Value, context, out value, out error))
        {
            value = CompiledValue.Null;
            return false;
        }

        if (!typeCast.Type.Is(out PrimitiveType? runtimeType))
        {
            error = new PossibleDiagnostic($"Cannot compute value of type `{typeCast.Type}`", typeCast.TypeExpression);
            return false;
        }

        value = CompiledValue.CreateUnsafe(value.I32, runtimeType.RuntimeType);
        return true;
    }
    bool TryCompute(CompiledCast typeCast, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!TryCompute(typeCast.Value, context, out value, out error))
        {
            value = CompiledValue.Null;
            return false;
        }

        if (!typeCast.Type.Is(out PrimitiveType? primitiveType))
        {
            error = new PossibleDiagnostic($"Cannot cast to type `{typeCast.Type}`", typeCast.TypeExpression);
            return false;
        }

        if (!value.TryCast(primitiveType.RuntimeType, out CompiledValue casted))
        {
            error = new PossibleDiagnostic($"Failed to cast {value.ToStringValue()} to type {primitiveType.RuntimeType}", typeCast);
            return false;
        }

        value = casted;
        return true;
    }
    bool TryCompute(CompiledElementAccess indexCall, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!TryCompute(indexCall.Index, context, out CompiledValue index, out error))
        {
            value = CompiledValue.Null;
            return false;
        }

        if (indexCall.Base is CompiledString stringInstance)
        {
            if (index.Type == RuntimeType.F32)
            {
                error = new PossibleDiagnostic($"Invalid index type {index.Type}");
                value = CompiledValue.Null;
                return false;
            }

            if (stringInstance.IsUTF8)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(stringInstance.Value);
                if (index == bytes.Length)
                { value = new CompiledValue((byte)'\0'); }
                else if (index >= 0 && index < bytes.Length)
                { value = new CompiledValue(bytes[(int)index]); }
                else
                {
                    error = new PossibleDiagnostic($"Index {index} out of range");
                    value = CompiledValue.Null;
                    return false;
                }
            }
            else
            {
                if (index == stringInstance.Value.Length)
                { value = new CompiledValue('\0'); }
                else if (index >= 0 && index < stringInstance.Value.Length)
                { value = new CompiledValue(stringInstance.Value[(int)index]); }
                else
                {
                    error = new PossibleDiagnostic($"Index {index} out of range");
                    value = CompiledValue.Null;
                    return false;
                }
            }
            return true;
        }

        if (indexCall.Base is CompiledStackString stackString)
        {
            if (stackString.IsUTF8)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(stackString.Value);
                if (index == bytes.Length)
                {
                    if (!stackString.IsNullTerminated)
                    {
                        error = new PossibleDiagnostic($"Index {index} out of range");
                        value = CompiledValue.Null;
                        return false;
                    }

                    value = new CompiledValue((byte)'\0');
                }
                else if (index >= 0 && index < bytes.Length)
                {
                    value = new CompiledValue(bytes[(int)index]);
                }
                else
                {
                    error = new PossibleDiagnostic($"Index {index} out of range");
                    value = CompiledValue.Null;
                    return false;
                }
            }
            else
            {
                if (index == stackString.Value.Length)
                {
                    if (!stackString.IsNullTerminated)
                    {
                        error = new PossibleDiagnostic($"Index {index} out of range");
                        value = CompiledValue.Null;
                        return false;
                    }

                    value = new CompiledValue('\0');
                }
                else if (index >= 0 && index < stackString.Value.Length)
                {
                    value = new CompiledValue(stackString.Value[(int)index]);
                }
                else
                {
                    error = new PossibleDiagnostic($"Index {index} out of range");
                    value = CompiledValue.Null;
                    return false;
                }
            }

            return true;
        }

        if (indexCall.Base is CompiledList listLiteral)
        {
            return TryCompute(listLiteral.Values[(int)index], context, out value, out error);
        }

        value = CompiledValue.Null;
        error = new PossibleDiagnostic($"Cannot index into a runtime-only array", indexCall);
        return false;
    }
    bool TryCompute(CompiledFunctionReference functionAddressGetter, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = CompiledValue.Null;
        error = new PossibleDiagnostic($"Cannot compute runtime-only references", functionAddressGetter);
        return false;
    }
    bool TryCompute(CompiledTemplateParameterAccess expression, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (context.Frames.Count == 0)
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"no", expression);
            return false;
        }

        if (context.Frames.Last.Function.TemplateArguments is null)
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"no", expression);
            return false;
        }

        if (!context.Frames.Last.Function.TemplateArguments.TryGetValue(expression.Parameter.Identifier.Content, out CompiledTemplateArgument? compiledTemplateArgument))
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"no", expression);
            return false;
        }

        if (!Utils.ReferenceEquals(compiledTemplateArgument.Definition, expression.Parameter))
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"no", expression);
            return false;
        }

        if (compiledTemplateArgument is not CompiledTemplateArgumentValue w)
        {
            value = CompiledValue.Null;
            error = new PossibleDiagnostic($"Template argument `{compiledTemplateArgument.Definition}` is not a value", expression);
            return false;
        }

        value = w.Value;
        error = null;
        return true;
    }

    bool TryCompute([NotNullWhen(true)] CompiledExpression? statement, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
        => TryCompute(statement, EvaluationContext.Empty, out value, out error);
    bool TryCompute(IEnumerable<CompiledExpression>? statements, EvaluationContext context, [NotNullWhen(true)] out ImmutableArray<CompiledValue> values, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (statements is null)
        {
            values = ImmutableArray<CompiledValue>.Empty;
            error = new PossibleDiagnostic($"Cannot compute nothingness");
            return false;
        }

        ImmutableArray<CompiledValue>.Builder result = ImmutableArray.CreateBuilder<CompiledValue>();
        foreach (CompiledExpression statement in statements)
        {
            if (!TryCompute(statement, context, out CompiledValue value, out error))
            {
                values = ImmutableArray<CompiledValue>.Empty;
                return false;
            }

            result.Add(value);
        }

        values = result.ToImmutable();
        error = null;
        return true;
    }
    bool TryCompute([NotNullWhen(true)] CompiledExpression? statement, EvaluationContext context, out CompiledValue value, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = CompiledValue.Null;

        if (statement is null)
        {
            error = new PossibleDiagnostic($"Cannot compute nothingness");
            return false;
        }

        error = new PossibleDiagnostic($"Cannot compute runtime-only expressions ({statement.GetType().Name})", statement);
        return statement switch
        {
            CompiledConstantValue v => TryCompute(v, context, out value, out error),
            CompiledBinaryOperatorCall v => TryCompute(v, context, out value, out error),
            CompiledUnaryOperatorCall v => TryCompute(v, context, out value, out error),
            CompiledDereference v => TryCompute(v, context, out value, out error),
            CompiledFunctionCall v => TryCompute(v, context, out value, out error),
            CompiledSizeof v => TryCompute(v, context, out value, out error),
            CompiledVariableAccess v => TryCompute(v, context, out value, out error),
            CompiledParameterAccess v => TryCompute(v, context, out value, out error),
            CompiledReinterpretation v => TryCompute(v, context, out value, out error),
            CompiledCast v => TryCompute(v, context, out value, out error),
            CompiledElementAccess v => TryCompute(v, context, out value, out error),
            CompiledArgument v => TryCompute(v.Value, context, out value, out error),
            CompiledFunctionReference v => TryCompute(v, context, out value, out error),
            CompiledEnumMemberAccess v => TryCompute(v.EnumMember.Value, context, out value, out error),
            CompiledTemplateParameterAccess v => TryCompute(v, context, out value, out error),
            CompiledLambda => false, // todo

            CompiledString => false,
            CompiledStackString => false,
            CompiledExternalFunctionCall => false,
            CompiledRuntimeCall => false,
            CompiledFieldAccess => false,
            CompiledStackAllocation => false,
            CompiledConstructorCall => false,
            CompiledGetReference => false,
            CompiledList => false,
            CompiledPack => false,
            CompiledDummyExpression => false,
            CompiledRegisterAccess => false,
            CompiledLabelReference => false,
            CompiledExpressionVariableAccess => false,
            CompiledCompilerVariableAccess => false,

            _ => throw new UnreachableException(statement.GetType().Name),
        };
    }

    bool TryEvaluate(ICompiledFunctionDefinition function, ImmutableArray<CompiledArgument> parameters, EvaluationContext context, out CompiledValue? value, [NotNullWhen(true)] out ImmutableArray<RuntimeStatement2> runtimeStatements, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = default;
        runtimeStatements = default;

        CompiledFunction? found = GeneratedFunctions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, function) && TemplateArgumentsEquals(v.TemplateArguments, null));

        if (found is null)
        {
            error = new PossibleDiagnostic($"Function {function.ToReadable()} not compiled", function);
            return false;
        }

        if (TryCompute(parameters, context, out ImmutableArray<CompiledValue> parameterValues, out error)
            && TryEvaluate(found, parameterValues, context, out value, out runtimeStatements, out error))
        { return true; }

        return false;
    }
    bool TryEvaluate(ICompiledFunctionDefinition function, ImmutableArray<CompiledExpression> parameters, EvaluationContext context, out CompiledValue? value, [NotNullWhen(true)] out ImmutableArray<RuntimeStatement2> runtimeStatements, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = default;
        runtimeStatements = default;

        CompiledFunction? found = GeneratedFunctions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, function) && TemplateArgumentsEquals(v.TemplateArguments, null));

        if (found is null)
        {
            error = new PossibleDiagnostic($"Function {function.ToReadable()} not compiled", function);
            return false;
        }

        if (TryCompute(parameters, context, out ImmutableArray<CompiledValue> parameterValues, out error)
            && TryEvaluate(found, parameterValues, context, out value, out runtimeStatements, out error))
        { return true; }

        return false;
    }
    bool TryEvaluate(CompiledFunction function, ImmutableArray<CompiledValue> parameterValues, EvaluationContext context, out CompiledValue? value, [NotNullWhen(true)] out ImmutableArray<RuntimeStatement2> runtimeStatements, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        value = null;
        runtimeStatements = default;

        {
            ImmutableArray<CompiledValue>.Builder castedParameterValues = ImmutableArray.CreateBuilder<CompiledValue>(parameterValues.Length);
            for (int i = 0; i < parameterValues.Length; i++)
            {
                if (!parameterValues[i].TryCast(function.Function.Parameters[i].Type, out CompiledValue castedValue))
                {
                    // Debugger.Break();
                    error = new PossibleDiagnostic($"Argument {i}: Can't cast value {parameterValues[i]} of type `{parameterValues[i].Type}` to `{function.Function.Parameters[i].Type}`");
                    return false;
                }

                if (!function.Function.Parameters[i].Type.SameAs(castedValue.Type))
                {
                    // Debugger.Break();
                    error = new PossibleDiagnostic($"Argument {i}: Expected `{function.Function.Parameters[i].Type}` but passed `{castedValue.Type}`");
                    return false;
                }

                castedParameterValues.Add(castedValue);
            }
            parameterValues = castedParameterValues.MoveToImmutable();
        }

        if (function.Function.ReturnSomething)
        {
            if (!function.Function.Type.Is<PrimitiveType>())
            {
                error = new PossibleDiagnostic($"Can't evalute functions with not primitive return types");
                return false;
            }
        }

        if (context.Frames.Count > 8)
        {
            error = new PossibleDiagnostic($"Call stack reached it's maximum value ({8})");
            return false;
        }

        using (context.Frames.PushAuto(new EvaluationFrame(function)))
        {
            for (int i = 0; i < parameterValues.Length; i++)
            {
                context.Frames.Last.Parameters.Add(function.Function.Parameters[i].Identifier, parameterValues[i]);
            }

            if (!TryEvaluate(function.Body, context, out error))
            { return false; }

            if (function.Function.ReturnSomething)
            {
                if (context.Frames?.LastOrDefault is null)
                { throw new InternalExceptionWithoutContext(); }

                if (!context.Frames.LastOrDefault.ReturnValue.HasValue)
                {
                    error = new PossibleDiagnostic($"Function `{function.ToReadable()}` didn't return anything");
                    return false;
                }

                value = context.Frames.LastOrDefault.ReturnValue.Value;
            }
            else
            {
                if (context.Frames?.LastOrDefault is null)
                { throw new InternalExceptionWithoutContext(); }

                if (context.Frames.LastOrDefault.ReturnValue.HasValue)
                {
                    error = new PossibleDiagnostic($"Function `{function.ToReadable()}` did return something");
                    return false;
                }

                value = CompiledValue.Null;
            }
        }

        runtimeStatements = context.RuntimeStatements.ToImmutableArray();
        error = null;
        return true;
    }
    bool TryEvaluate(CompiledWhileLoop whileLoop, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        const int MaxIterations = 64;
        int iterations = MaxIterations;

        while (true)
        {
            if (!TryCompute(whileLoop.Condition, context, out CompiledValue condition, out error))
            { return false; }

            if (!condition)
            { break; }

            if (iterations-- < 0)
            {
                error = new PossibleDiagnostic($"While loop reached it's maximum allowed iteration count ({MaxIterations})", whileLoop);
                return false;
            }

            if (!TryEvaluate(whileLoop.Body, context, out error))
            {
                context.IsBreaking = false;
                return false;
            }

            if (context.IsBreaking)
            { break; }

            context.IsBreaking = false;
        }

        context.IsBreaking = false;
        error = null;
        return true;
    }
    bool TryEvaluate(CompiledForLoop forLoop, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        const int MaxIterations = 5048;
        int iterations = MaxIterations;

        context.PushScope();

        if (forLoop.Initialization is not null && !TryEvaluate(forLoop.Initialization, context, out error))
        { return false; }

        while (true)
        {
            CompiledValue condition;
            if (forLoop.Condition is null)
            { condition = true; }
            else if (!TryCompute(forLoop.Condition, context, out condition, out error))
            { return false; }

            if (!condition)
            { break; }

            if (iterations-- < 0)
            {
                error = new PossibleDiagnostic($"For loop reached it's maximum allowed iteration count ({MaxIterations})", forLoop);
                return false;
            }

            if (!TryEvaluate(forLoop.Body, context, out error))
            {
                context.IsBreaking = false;
                return false;
            }

            if (context.IsBreaking)
            { break; }

            if (forLoop.Step is not null && !TryEvaluate(forLoop.Step, context, out error))
            { return false; }

            context.IsBreaking = false;
        }

        context.IsBreaking = false;
        context.PopScope();
        error = null;
        return true;
    }
    bool TryEvaluate(CompiledIf ifContainer, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        CompiledBranch current = ifContainer;
        while (true)
        {
            switch (current)
            {
                case CompiledIf _if:
                {
                    if (!TryCompute(_if.Condition, context, out CompiledValue condition, out error))
                    { return false; }

                    if (condition)
                    { return TryEvaluate(_if.Body, context, out error); }

                    if (_if.Next is null)
                    { return true; }

                    current = _if.Next;
                    break;
                }
                case CompiledElse _else:
                {
                    return TryEvaluate(_else.Body, context, out error);
                }
                default:
                    throw new UnreachableException(current.GetType().Name);
            }
        }
    }
    bool TryEvaluate(CompiledBlock block, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        context.PushScope();
        bool result = TryEvaluate(block.Statements, context, out error);
        context.PopScope();
        return result;
    }
    bool TryEvaluate(CompiledVariableDefinition variableDefinition, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        CompiledValue value;

        if (context.Frames.LastOrDefault is null)
        {
            error = new PossibleDiagnostic($"Unexpected variable definition", variableDefinition);
            return false;
        }

        if (variableDefinition.InitialValue is null &&
            variableDefinition.Type.ToString() != StatementKeywords.Var)
        {
            if (!GetInitialValue(variableDefinition.Type, out value))
            {
                error = new PossibleDiagnostic($"Couldn't get an initial value for {variableDefinition.Type}", variableDefinition.TypeExpression);
                return false;
            }
        }
        else
        {
            if (!TryCompute(variableDefinition.InitialValue, context, out value, out error))
            { return false; }
        }

        if (context.Frames.LastOrDefault.Scopes.LastOrDefault is null)
        {
            error = new PossibleDiagnostic($"Unexpected variable definition", variableDefinition);
            return false;
        }

        if (!context.Frames.LastOrDefault.Scopes.LastOrDefault.Variables.TryAdd(variableDefinition, value))
        {
            error = new PossibleDiagnostic($"Variable `{variableDefinition.Identifier}` already exists", variableDefinition);
            return false;
        }

        error = null;
        return true;
    }
    bool TryEvaluate(CompiledSetter anyAssignment, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!TryCompute(anyAssignment.Value, context, out CompiledValue value, out error))
        { return false; }

        if (anyAssignment.Target is CompiledVariableAccess targetVariable)
        {
            if (!context.TrySetVariable(targetVariable.Variable, value))
            {
                error = new PossibleDiagnostic($"Variable `{targetVariable.Variable}` not found", targetVariable, isTellingNothing: true);
                return false;
            }
        }
        else if (anyAssignment.Target is CompiledParameterAccess targetParameter)
        {
            if (!context.TrySetParameter(targetParameter.Parameter.Identifier, value))
            {
                error = new PossibleDiagnostic($"Variable `{targetParameter.Parameter.Identifier}` not found", targetParameter, isTellingNothing: true);
                return false;
            }
        }
        else
        {
            error = new PossibleDiagnostic($"Unsupported assign target {anyAssignment.Target.GetType().Name}", anyAssignment.Target);
            return false;
        }

        return true;
    }
    bool TryEvaluate(CompiledReturn keywordCall, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        context.IsReturning = true;

        if (keywordCall.Value is not null)
        {
            if (!TryCompute(keywordCall.Value, context, out CompiledValue returnValue, out error))
            { return false; }

            context.Frames.Last.ReturnValue = returnValue;
        }

        error = null;
        return true;
    }
    bool TryEvaluate(CompiledBreak keywordCall, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        context.IsBreaking = true;
        error = null;
        return true;
    }
    bool TryEvaluate(CompiledContinue keywordCall, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        // TODO
        error = new PossibleDiagnostic("todo");
        return false;
    }
    bool TryEvaluate(CompiledCrash keywordCall, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = new PossibleDiagnostic($"Cannot evaluate crash call", keywordCall);
        return false;
    }
    bool TryEvaluate(CompiledGoto keywordCall, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = new PossibleDiagnostic($"Cannot evaluate goto", keywordCall);
        return false;
    }
    bool TryEvaluate(CompiledDelete keywordCall, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = new PossibleDiagnostic($"Cannot evaluate delete call", keywordCall);
        return false;
    }
    bool TryEvaluate(CompiledStatement statement, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error) => statement switch
    {
        CompiledExpression v => TryCompute(v, context, out _, out error),
        CompiledBlock v => TryEvaluate(v, context, out error),
        CompiledVariableDefinition v => TryEvaluate(v, context, out error),
        CompiledWhileLoop v => TryEvaluate(v, context, out error),
        CompiledForLoop v => TryEvaluate(v, context, out error),
        CompiledSetter v => TryEvaluate(v, context, out error),
        CompiledReturn v => TryEvaluate(v, context, out error),
        CompiledCrash v => TryEvaluate(v, context, out error),
        CompiledBreak v => TryEvaluate(v, context, out error),
        CompiledContinue v => TryEvaluate(v, context, out error),
        CompiledGoto v => TryEvaluate(v, context, out error),
        CompiledDelete v => TryEvaluate(v, context, out error),
        CompiledIf v => TryEvaluate(v, context, out error),
        _ => throw new UnreachableException(statement.GetType().Name),
    };
    bool TryEvaluate(ImmutableArray<CompiledStatement> statements, EvaluationContext context, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        foreach (CompiledStatement statement in statements)
        {
            if (!TryEvaluate(statement, context, out error))
            { return false; }

            if (context.IsReturning || context.IsBreaking)
            { break; }
        }
        error = null;
        return true;
    }

    #endregion

    #region Find Size

    public static bool FindBitWidth(GeneralType type, out BitWidth size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        if (!FindSize(type, out int s, out error, runtime)) return false;
        switch (s)
        {
            case 1: size = BitWidth._8; return true;
            case 2: size = BitWidth._16; return true;
            case 4: size = BitWidth._32; return true;
            case 8: size = BitWidth._64; return true;
            default:
                error = new PossibleDiagnostic($"E");
                return false;
        }
    }

    public static bool FindSize(GeneralType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime) => type switch
    {
        UnknownType v => FindSize(v, out size, out error, runtime),
        PointerType v => FindSize(v, out size, out error, runtime),
        ReferenceType v => FindSize(v, out size, out error, runtime),
        ArrayType v => FindSize(v, out size, out error, runtime),
        FunctionType v => FindSize(v, out size, out error, runtime),
        StructType v => FindSize(v, out size, out error, runtime),
        UnresolvedTemplateType v => FindSize(v, out size, out error, runtime),
        PrimitiveType v => FindSize(v, out size, out error, runtime),
        AnyType v => FindSize(v, out size, out error, runtime),
        VoidType v => FindSize(v, out size, out error, runtime),
        AliasType v => FindSize(v, out size, out error, runtime),
        EnumType v => FindSize(v, out size, out error, runtime),
        TupleType v => FindSize(v, out size, out error, runtime),
        _ => throw new UnreachableException(type.GetType().Name),
    };
    static bool FindSize(UnknownType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = 0;
        error = new PossibleDiagnostic($"Unknown type");
        return false;
    }
    static bool FindSize(PointerType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = runtime.PointerSize;
        error = null;
        return true;
    }
    static bool FindSize(ReferenceType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = runtime.PointerSize;
        error = null;
        return true;
    }
    static bool FindSize(FunctionType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = runtime.PointerSize;
        error = null;
        return true;
    }
    static bool FindSize(ArrayType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;

        if (type.Length is null)
        {
            error = new PossibleDiagnostic($"Array type doesn't have a size");
            return false;
        }

        if (!FindSize(type.Of, out int elementSize, out error, runtime)) return false;

        if (!type.TryGetLength(out int length))
        {
            error = new PossibleDiagnostic($"Couldn't get the length of the array");
            return false;
        }

        size = elementSize * length;
        error = null;
        return true;
    }
    static bool FindSize(StructType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = 0;

        foreach (CompiledField field in type.Struct.GetFieldsRecursively())
        {
            GeneralType fieldType = type.ReplaceType(field.Type, out error);
            if (error is not null) return false;
            if (!FindSize(fieldType, out int fieldSize, out error, runtime)) return false;
            size += fieldSize;
        }

        error = null;
        return true;
    }
    static bool FindSize(UnresolvedTemplateType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = new PossibleDiagnostic($"Unresolved template parameter doesn't have a size");
        return false;
    }
    static bool FindSize(AnyType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = error = new PossibleDiagnostic($"Can't get the size of type `{type}`");
        return false;
    }
    static bool FindSize(VoidType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = error = new PossibleDiagnostic($"Can't get the size of type `{type}`");
        return false;
    }
    static bool FindSize(PrimitiveType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = default;
        switch (type.Type)
        {
            case PrimitiveTypeKind.U8: size = 1; return true;
            case PrimitiveTypeKind.I8: size = 1; return true;
            case PrimitiveTypeKind.U16: size = 2; return true;
            case PrimitiveTypeKind.I16: size = 2; return true;
            case PrimitiveTypeKind.U32: size = 4; return true;
            case PrimitiveTypeKind.I32: size = 4; return true;
            case PrimitiveTypeKind.U64: size = 8; return true;
            case PrimitiveTypeKind.I64: size = 8; return true;
            case PrimitiveTypeKind.F32: size = 4; return true;
            default: throw new UnreachableException(type.Type.ToString());
        }
    }
    static bool FindSize(AliasType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        return FindSize(type.Value, out size, out error, runtime);
    }
    static bool FindSize(EnumType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        return FindSize(type.Definition.Type, out size, out error, runtime);
    }
    static bool FindSize(TupleType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = 0;

        foreach (GeneralType item in type.Items)
        {
            if (!FindSize(item, out int itemSize, out error, runtime)) return false;
            size += itemSize;
        }

        error = null;
        return true;
    }

    public static bool FindSize(CompiledTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime) => type switch
    {
        CompiledPointerTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledReferenceTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledArrayTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledFunctionTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledStructTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledUnresolvedTemplateTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledAnyTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledVoidTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledPrimitiveTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledAliasTypeExpression v => FindSize(v, out size, out error, runtime),
        CompiledEnumTypeExpression v => FindSize(v, out size, out error, runtime),
        _ => throw new UnreachableException(type.GetType().Name),
    };
    static bool FindSize(CompiledPointerTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = runtime.PointerSize;
        error = null;
        return true;
    }
    static bool FindSize(CompiledReferenceTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = runtime.PointerSize;
        error = null;
        return true;
    }
    static bool FindSize(CompiledFunctionTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = runtime.PointerSize;
        error = null;
        return true;
    }
    static bool FindSize(CompiledArrayTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;

        if (type.Length is null)
        {
            error = new PossibleDiagnostic($"Array type doesn't have a size", type);
            return false;
        }

        if (!FindSize(type.Of, out int elementSize, out error, runtime)) return false;

        if (type.Length is not CompiledConstantValue evaluatedStatement)
        {
            error = new PossibleDiagnostic($"Can't compute the array type's length", type.Length, new PossibleDiagnostic($"Can't compute `{type.Length}`", type.Length));
            return false;
        }

        size = elementSize * (int)evaluatedStatement.Value;
        error = null;
        return true;
    }
    static bool FindSize(CompiledStructTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = 0;

        foreach (CompiledField field in type.Struct.GetFieldsRecursively())
        {
            if (!FindSize(field.Type, out int fieldSize, out error, runtime)) return false;
            size += fieldSize;
        }

        error = null;
        return true;
    }
    static bool FindSize(CompiledUnresolvedTemplateTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = new PossibleDiagnostic($"Unresolved template parameter doesn't have a size", type);
        return false;
    }
    static bool FindSize(CompiledAnyTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = new PossibleDiagnostic($"Can't get the size of type `{type}`", type);
        return false;
    }
    static bool FindSize(CompiledVoidTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = new PossibleDiagnostic($"Can't get the size of type `{type}`", type);
        return false;
    }
    static bool FindSize(CompiledPrimitiveTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        size = default;
        error = default;
        switch (type.Type)
        {
            case PrimitiveTypeKind.U8: size = 1; return true;
            case PrimitiveTypeKind.I8: size = 1; return true;
            case PrimitiveTypeKind.U16: size = 2; return true;
            case PrimitiveTypeKind.I16: size = 2; return true;
            case PrimitiveTypeKind.U32: size = 4; return true;
            case PrimitiveTypeKind.I32: size = 4; return true;
            case PrimitiveTypeKind.U64: size = 8; return true;
            case PrimitiveTypeKind.I64: size = 8; return true;
            case PrimitiveTypeKind.F32: size = 4; return true;
            default: throw new UnreachableException(type.Type.ToString());
        }
    }
    static bool FindSize(CompiledAliasTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        return FindSize(type.Value, out size, out error, runtime);
    }
    static bool FindSize(CompiledEnumTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error, RuntimeInfo runtime)
    {
        return FindSize(type.Definition.Type, out size, out error, runtime);
    }

    #endregion

    #region IsObservable

    [Flags]
    public enum StatementComplexity
    {
        None = 0,
        Volatile = 1,
        Complex = 2,
        Bruh = 4,
    }

    public static StatementComplexity GetStatementComplexity(IEnumerable<CompiledExpression> statements)
    {
        StatementComplexity res = StatementComplexity.None;
        foreach (CompiledExpression statement in statements) res |= GetStatementComplexity(statement);
        return res;
    }

    public static StatementComplexity GetStatementComplexity(CompiledTypeExpression statement) => statement.FinalValue switch
    {
        CompiledArrayTypeExpression v => (v.Length is null || v.ComputedLength.HasValue) ? StatementComplexity.None : GetStatementComplexity(v.Length),
        CompiledAnyTypeExpression => StatementComplexity.None,
        CompiledVoidTypeExpression => StatementComplexity.None,
        CompiledPrimitiveTypeExpression => StatementComplexity.None,
        CompiledFunctionTypeExpression v => GetStatementComplexity(v.ReturnType) | v.Parameters.Select(GetStatementComplexity).Aggregate(StatementComplexity.None, (a, b) => a | b),
        CompiledUnresolvedTemplateTypeExpression => StatementComplexity.Bruh,
        CompiledPointerTypeExpression v => GetStatementComplexity(v.To),
        CompiledReferenceTypeExpression v => GetStatementComplexity(v.To),
        CompiledStructTypeExpression v => StatementComplexity.None,
        _ => throw new UnreachableException(statement.GetType().Name),
    };

    public static StatementComplexity GetStatementComplexity(CompiledExpression statement) => statement switch
    {
        CompiledSizeof v => GetStatementComplexity(v.Of),
        CompiledArgument v => GetStatementComplexity(v.Value) | ((v.Cleanup.Deinitializer is not null || v.Cleanup.Deallocator is not null) ? StatementComplexity.Complex | StatementComplexity.Volatile : StatementComplexity.None),
        CompiledBinaryOperatorCall v => GetStatementComplexity(v.Left) | GetStatementComplexity(v.Right) | StatementComplexity.Complex,
        CompiledUnaryOperatorCall v => GetStatementComplexity(v.Expression) | StatementComplexity.Complex,
        CompiledConstantValue => StatementComplexity.None,
        CompiledRegisterAccess => StatementComplexity.None,
        CompiledVariableAccess => StatementComplexity.None,
        CompiledExpressionVariableAccess => StatementComplexity.None,
        CompiledParameterAccess => StatementComplexity.None,
        CompiledFunctionReference => StatementComplexity.None,
        CompiledLabelReference => StatementComplexity.None,
        CompiledFieldAccess v => GetStatementComplexity(v.Object),
        CompiledElementAccess v => GetStatementComplexity(v.Base) | GetStatementComplexity(v.Index),
        CompiledGetReference v => GetStatementComplexity(v.Of),
        CompiledDereference v => GetStatementComplexity(v.Address),
        CompiledStackAllocation v => GetStatementComplexity(v.TypeExpression) | GetStatementComplexity(v.Initialization.Select(v => v.Value)),
        CompiledConstructorCall v => GetStatementComplexity(v.Object) | GetStatementComplexity(v.Arguments) | GetStatementComplexity(v.Initialization.Select(v => v.Value)) | StatementComplexity.Complex | StatementComplexity.Volatile,
        CompiledCast v => GetStatementComplexity(v.TypeExpression) | GetStatementComplexity(v.Value) | StatementComplexity.Complex,
        CompiledReinterpretation v => GetStatementComplexity(v.TypeExpression) | GetStatementComplexity(v.Value),
        CompiledRuntimeCall v => GetStatementComplexity(v.Arguments) | StatementComplexity.Complex | StatementComplexity.Volatile,
        CompiledFunctionCall v => GetStatementComplexity(v.Arguments) | StatementComplexity.Complex | StatementComplexity.Volatile,
        CompiledExternalFunctionCall v => GetStatementComplexity(v.Arguments) | StatementComplexity.Volatile,
        CompiledDummyExpression => StatementComplexity.Bruh,
        CompiledString => StatementComplexity.Complex | StatementComplexity.Volatile,
        CompiledStackString => StatementComplexity.None,
        CompiledPack v => GetStatementComplexity(v.Values),
        CompiledEnumMemberAccess v => GetStatementComplexity(v.EnumMember.Value),
        CompiledList v => GetStatementComplexity(v.Values) | StatementComplexity.None,
        _ => throw new UnreachableException(statement.GetType().Name),
    };

    #endregion

    #region Visit

    static IEnumerable<CompiledStatement> Visit(IEnumerable<CompiledTypeExpression> type)
    {
        foreach (CompiledTypeExpression v in type)
        {
            foreach (CompiledStatement v2 in Visit(v)) yield return v2;
        }
    }

    static IEnumerable<CompiledStatement> Visit(CompiledTypeExpression? type)
    {
        switch (type)
        {
            case CompiledAnyTypeExpression:
                break;
            case CompiledVoidTypeExpression:
                break;
            case CompiledPrimitiveTypeExpression:
                break;
            case CompiledAliasTypeExpression v:
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                break;
            case CompiledEnumTypeExpression:
                break;
            case CompiledPointerTypeExpression v:
                foreach (CompiledStatement v2 in Visit(v.To)) yield return v2;
                break;
            case CompiledReferenceTypeExpression v:
                foreach (CompiledStatement v2 in Visit(v.To)) yield return v2;
                break;
            case CompiledFunctionTypeExpression v:
                foreach (CompiledStatement v2 in Visit(v.ReturnType)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Parameters)) yield return v2;
                break;
            case CompiledUnresolvedTemplateTypeExpression:
                break;
            case CompiledStructTypeExpression:
                break;
            case CompiledArrayTypeExpression v:
                foreach (CompiledStatement v2 in Visit(v.Of)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Length)) yield return v2;
                break;
        }
    }

    public static IEnumerable<CompiledStatement> Visit(IEnumerable<CompiledStatement> type)
    {
        foreach (CompiledStatement v in type)
        {
            foreach (CompiledStatement v2 in Visit(v)) yield return v2;
        }
    }

    public static IEnumerable<CompiledStatement> Visit(CompiledStatement? statement)
    {
        switch (statement)
        {
            case CompiledVariableDefinition v:
                yield return v;
                if (v.InitialValue is not null)
                {
                    foreach (CompiledStatement v2 in Visit(v.InitialValue)) yield return v2;
                }
                foreach (CompiledStatement v2 in Visit(v.TypeExpression)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Cleanup)) yield return v2;
                break;
            case CompiledSizeof v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Of)) yield return v2;
                break;
            case CompiledReturn v:
                yield return v;
                if (v.Value is not null)
                {
                    foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                }
                break;
            case CompiledCrash v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                break;
            case CompiledBreak v:
                yield return v;
                break;
            case CompiledContinue v:
                yield return v;
                break;
            case CompiledDelete v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Cleanup)) yield return v2;
                break;
            case CompiledGoto v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                break;
            case CompiledBinaryOperatorCall v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Left)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Right)) yield return v2;
                break;
            case CompiledUnaryOperatorCall v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Expression)) yield return v2;
                break;
            case CompiledConstantValue v:
                yield return v;
                break;
            case CompiledRegisterAccess v:
                yield return v;
                break;
            case CompiledVariableAccess v:
                yield return v;
                break;
            case CompiledExpressionVariableAccess v:
                yield return v;
                break;
            case CompiledParameterAccess v:
                yield return v;
                break;
            case CompiledFunctionReference v:
                yield return v;
                break;
            case CompiledLabelReference v:
                yield return v;
                break;
            case CompiledFieldAccess v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Object)) yield return v2;
                break;
            case CompiledElementAccess v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Base)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Index)) yield return v2;
                break;
            case CompiledGetReference v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Of)) yield return v2;
                break;
            case CompiledSetter v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Target)) yield return v2;
                break;
            case CompiledDereference v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Address)) yield return v2;
                break;
            case CompiledWhileLoop v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Condition)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Body)) yield return v2;
                break;
            case CompiledForLoop v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Initialization)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Condition)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Step)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Body)) yield return v2;
                break;
            case CompiledIf v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Condition)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Body)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Next)) yield return v2;
                break;
            case CompiledElse v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Body)) yield return v2;
                break;
            case CompiledStackAllocation v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.TypeExpression)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Initialization)) yield return v2;
                break;
            case CompiledConstructorCall v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Object)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Arguments)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Initialization)) yield return v2;
                break;
            case CompiledInitializationItem v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                break;
            case CompiledCast v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.TypeExpression)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                break;
            case CompiledReinterpretation v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                break;
            case CompiledRuntimeCall v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Function)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Arguments)) yield return v2;
                break;
            case CompiledFunctionCall v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Arguments)) yield return v2;
                break;
            case CompiledExternalFunctionCall v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Arguments)) yield return v2;
                break;
            case CompiledBlock v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Statements)) yield return v2;
                break;
            case CompiledLabelDeclaration v:
                yield return v;
                break;
            case CompiledDummyExpression v:
                yield return v;
                break;
            case CompiledString v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Allocator)) yield return v2;
                break;
            case CompiledStackString v:
                yield return v;
                break;
            case CompiledEmptyStatement v:
                yield return v;
                break;
            case CompiledArgument v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Value)) yield return v2;
                foreach (CompiledStatement v2 in Visit(v.Cleanup)) yield return v2;
                break;
            case CompiledCleanup v:
                yield return v;
                break;
            case CompiledCompilerVariableAccess v:
                yield return v;
                break;
            case CompiledList v:
                yield return v;
                foreach (CompiledStatement v1 in Visit(v.Values)) yield return v1;
                break;
            case CompiledPack v:
                yield return v;
                foreach (CompiledStatement v2 in Visit(v.Values)) yield return v2;
                break;
            case CompiledMeowExpression v:
                yield return v;
                break;
            case CompiledEnumMemberAccess v:
                yield return v;
                break;
            case CompiledLambda v:
                yield return v;
                break;
            case CompiledTemplateParameterAccess v:
                yield return v;
                break;
            case null:
                break;
            default:
                throw new UnreachableException(statement.GetType().Name);
        }
    }

    #endregion

    static ImmutableArray<CompiledStatement> ReduceStatements<TStatement>(ImmutableArray<TStatement> statements, DiagnosticsCollection diagnostics, bool didNotify = false)
        where TStatement : CompiledStatement
    {
        ImmutableArray<CompiledStatement>.Builder result = ImmutableArray.CreateBuilder<CompiledStatement>();

        foreach (TStatement statement in statements)
        {
            result.AddRange(ReduceStatements(statement, diagnostics, didNotify));
        }

        return result.ToImmutable();
    }

    static ImmutableArray<CompiledStatement> ReduceStatements(CompiledStatement statement, DiagnosticsCollection diagnostics, bool didNotify = false)
    {
        if (statement
            is CompiledEmptyStatement
            or CompiledMeowExpression)
        {
            return ImmutableArray<CompiledStatement>.Empty;
        }

        if (statement is CompiledBlock compiledBlock)
        {
            if (!compiledBlock.Statements.Any(v => v is CompiledVariableDefinition))
            {
                return ReduceStatements(compiledBlock.Statements, diagnostics, didNotify);
            }
            return ImmutableArray.Create(statement);
        }

        if (statement is CompiledPack compiledPack)
        {
            return ReduceStatements(compiledPack.Values, diagnostics, didNotify);
        }

        if (statement is not CompiledExpression statementWithValue)
        {
            return ImmutableArray.Create(statement);
        }

        if (statementWithValue
            is CompiledRuntimeCall
            or CompiledFunctionCall
            or CompiledExternalFunctionCall)
        {
            return ImmutableArray.Create(statement);
        }

        if (statementWithValue.SaveValue)
        {
            return ImmutableArray.Create(statement);
        }

        if (statementWithValue
            is CompiledSizeof
            or CompiledConstantValue
            or CompiledRegisterAccess
            or CompiledVariableAccess
            or CompiledExpressionVariableAccess
            or CompiledParameterAccess
            or CompiledFunctionReference
            or CompiledLabelReference
            or CompiledFieldAccess
            or CompiledStackAllocation
            or CompiledString
            or CompiledList
            or CompiledStackString
            or CompiledEnumMemberAccess)
        {
            if (!didNotify)
            {
                diagnostics.Add(DiagnosticAt.Warning($"Trimming unnecessary expression", statementWithValue));
                didNotify = true;
            }

            return ImmutableArray<CompiledStatement>.Empty;
        }

        return statementWithValue switch
        {
            CompiledArgument v => ReduceStatements(v.Value, diagnostics, didNotify),
            CompiledBinaryOperatorCall v => ReduceStatements(v.Left, diagnostics, didNotify).AddRange(ReduceStatements(v.Right, diagnostics, didNotify)),
            CompiledUnaryOperatorCall v => ReduceStatements(v.Expression, diagnostics, didNotify),
            CompiledElementAccess v => ReduceStatements(v.Base, diagnostics, didNotify).AddRange(ReduceStatements(v.Index, diagnostics, didNotify)),
            CompiledGetReference v => ReduceStatements(v.Of, diagnostics, didNotify),
            CompiledDereference v => ReduceStatements(v.Address, diagnostics, didNotify),
            CompiledConstructorCall v => ReduceStatements(v.Arguments, diagnostics, didNotify),
            CompiledCast v => ReduceStatements(v.Value, diagnostics, didNotify),
            CompiledReinterpretation v => ReduceStatements(v.Value, diagnostics, didNotify),
            CompiledDummyExpression v => ReduceStatements(v.Statement, diagnostics, didNotify),
            _ => throw new UnreachableException(statementWithValue.GetType().Name),
        };
    }

    bool CompileType(TypeInstance type, [NotNullWhen(true)] out GeneralType? result, DiagnosticsCollection diagnostics)
    {
        if (!CompileStatement(type, out CompiledTypeExpression? typeExpression, diagnostics))
        {
            result = null;
            return false;
        }

        if (!CompileType(typeExpression, out result, out PossibleDiagnostic? typeError))
        {
            diagnostics.Add(typeError.ToError(type));
            return false;
        }

        SetStatementType(type, result);

        return true;
    }
    public static bool CompileType(CompiledTypeExpression typeExpression, [NotNullWhen(true)] out GeneralType? type, [NotNullWhen(false)] out PossibleDiagnostic? error, bool ignoreValues = false)
    {
        type = null;
        error = null;

        switch (typeExpression)
        {
            case CompiledUnknownTypeExpression:
            {
                type = UnknownType.Instance;
                return true;
            }
            case CompiledAliasTypeExpression v:
            {
                if (!CompileType(v.Value, out GeneralType? aliasValue, out error, ignoreValues)) return false;
                type = new AliasType(aliasValue, v.Definition);
                return true;
            }
            case CompiledEnumTypeExpression v:
            {
                type = new EnumType(v.Definition);
                return true;
            }
            case CompiledArrayTypeExpression v:
            {
                if (!CompileType(v.Of, out GeneralType? ofType, out error, ignoreValues)) return false;
                if (v.Length is not null)
                {
                    static bool IsValidArrayLength(CompiledExpression expression, out CompiledConstantAccess? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
                    {
                        result = null;
                        error = null;

                        if (expression is CompiledTemplateParameterAccess w)
                        {
                            result = w;
                            return true;
                        }

                        if (expression is not CompiledConstantValue constantLength)
                        {
                            error = new PossibleDiagnostic($"Stack array type's length must be constant", expression);
                            return false;
                        }

                        if (constantLength.Value.Type == RuntimeType.F32)
                        {
                            error = new PossibleDiagnostic($"Stack array type's length cannot be a float", expression);
                            return false;
                        }
                        if (constantLength.Value.Type == RuntimeType.Null)
                        {
                            error = new PossibleDiagnostic($"Stack array type's length cannot be empty", expression);
                            return false;
                        }
                        if (constantLength.Value > int.MaxValue)
                        {
                            error = new PossibleDiagnostic($"Stack array type's length cannot be more than {int.MaxValue}", expression);
                            return false;
                        }
                        if (constantLength.Value < 0)
                        {
                            error = new PossibleDiagnostic($"Stack array type's length cannot be less than {0}", expression);
                            return false;
                        }
                        if (constantLength.Value != (int)constantLength.Value)
                        {
                            error = new PossibleDiagnostic($"Invalid stack array length {constantLength.Value}", expression);
                            return false;
                        }

                        result = constantLength;
                        return true;
                    }

                    if (IsValidArrayLength(v.Length, out CompiledConstantAccess? length, out PossibleDiagnostic? lengthError))
                    {
                        type = new ArrayType(ofType, length);
                    }
                    else
                    {
                        if (ignoreValues)
                        {
                            type = new ArrayType(ofType, null);
                        }
                        else
                        {
                            error = lengthError;
                            return false;
                        }
                    }
                }
                else
                {
                    type = new ArrayType(ofType, null);
                }
                return true;
            }
            case CompiledAnyTypeExpression:
            {
                type = AnyType.Any;
                return true;
            }
            case CompiledVoidTypeExpression:
            {
                type = VoidType.Void;
                return true;
            }
            case CompiledPrimitiveTypeExpression v:
            {
                type = new PrimitiveType(v.Type);
                return true;
            }
            case CompiledFunctionTypeExpression v:
            {
                if (!CompileType(v.ReturnType, out GeneralType? returnType, out error, ignoreValues)) return false;
                GeneralType[] parameters = new GeneralType[v.Parameters.Length];
                for (int i = 0; i < v.Parameters.Length; i++)
                {
                    if (!CompileType(v.Parameters[i], out parameters[i]!, out error, ignoreValues)) return false;
                }
                type = new FunctionType(returnType, parameters.AsImmutableUnsafe(), v.HasClosure);
                return true;
            }
            case CompiledUnresolvedTemplateTypeExpression v:
            {
                type = v.Definition is null ? new UnresolvedTemplateType(v.Definition ?? new TemplateParameterDefinition(new PhantomToken(v.Identifier), ImmutableArray<TypeInstance>.Empty, v.File), v.File) : new UnresolvedTemplateType(v.Definition, v.File);
                return true;
            }
            case CompiledPointerTypeExpression v:
            {
                if (!CompileType(v.To, out GeneralType? toType, out error, ignoreValues)) return false;
                type = new PointerType(toType);
                return true;
            }
            case CompiledReferenceTypeExpression v:
            {
                if (!CompileType(v.To, out GeneralType? toType, out error, ignoreValues)) return false;
                type = new ReferenceType(toType);
                return true;
            }
            case CompiledStructTypeExpression v:
            {
                type = new StructType(v.Struct, v.File, v.TemplateArguments);
                return true;
            }
            default: throw new UnreachableException();
        }
    }
}
