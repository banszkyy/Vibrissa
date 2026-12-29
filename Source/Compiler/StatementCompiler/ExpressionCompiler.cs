using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Tokens;

namespace Vibrissa.Compiler;

public partial class StatementCompiler
{
    bool CompileArguments(ImmutableArray<ArgumentExpression>? arguments, ImmutableArray<CompiledExpression> compiledArgumentExpressions, FunctionType function, [NotNullWhen(true)] out ImmutableArray<CompiledArgument> compiledArguments)
    {
        ImmutableArray<CompiledArgument>.Builder result = ImmutableArray.CreateBuilder<CompiledArgument>(compiledArgumentExpressions.Length);

        for (int i = 0; i < compiledArgumentExpressions.Length; i++)
        {
            ArgumentExpression? argument = arguments.HasValue ? arguments.Value[i] : null;
            CompiledExpression compiledArgumentExpression = compiledArgumentExpressions[i];
            GeneralType parameterType = function.Parameters[i];

            if (!IsAssignable(compiledArgumentExpression, parameterType, out CompiledExpression? assignedArgument, out PossibleDiagnostic? error, out _))
            { Diagnostics.Add(error.ToError(compiledArgumentExpression)); }
            compiledArgumentExpression = assignedArgument;

            CompiledCleanup? compiledCleanup = null;

            if (argument is not null)
            {
                bool canDeallocate = true; // temp type maybe?

                canDeallocate = canDeallocate && AllowDeallocate(compiledArgumentExpression.Type);

                if (StatementCanBeDeallocated(argument, out bool explicitDeallocate))
                {
                    if (explicitDeallocate && !canDeallocate)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate this value: parameter definition does not have a `{ModifierKeywords.Temp}` modifier", argument)); }
                }
                else
                {
                    if (explicitDeallocate)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate this value", compiledArgumentExpression)); }
                    canDeallocate = false;
                }

                if (canDeallocate)
                {
                    CompileCleanup(compiledArgumentExpression.Type, compiledArgumentExpression.Location, out compiledCleanup);
                }
            }

            result.Add(new CompiledArgument()
            {
                Value = compiledArgumentExpression,
                Type = compiledArgumentExpression.Type,
                Cleanup = compiledCleanup ?? new CompiledCleanup()
                {
                    Location = compiledArgumentExpression.Location,
                    TrashType = compiledArgumentExpression.Type,
                },
                Location = compiledArgumentExpression.Location,
                SaveValue = compiledArgumentExpression.SaveValue,
            });
        }

        compiledArguments = result.ToImmutable();
        return true;
    }
    bool CompileArguments(ImmutableArray<ArgumentExpression>? arguments, ImmutableArray<CompiledExpression> compiledArgumentExpressions, ICompiledFunctionDefinition compiledFunction, ImmutableDictionary<string, CompiledTemplateArgument>? templateArguments, [NotNullWhen(true)] out ImmutableArray<CompiledArgument> compiledArguments, int alreadyPassed = 0)
    {
        compiledArguments = ImmutableArray<CompiledArgument>.Empty;

        ImmutableArray<CompiledArgument>.Builder result = ImmutableArray.CreateBuilder<CompiledArgument>(compiledArgumentExpressions.Length);

        for (int i = 0; i < Math.Min(compiledArgumentExpressions.Length, arguments?.Length ?? compiledArgumentExpressions.Length); i++)
        {
            CompiledParameter parameter = compiledFunction.Parameters[i + alreadyPassed];
            ArgumentExpression? argument = arguments.HasValue ? arguments.Value[i] : null;
            CompiledExpression? compiledArgumentExpression = compiledArgumentExpressions[i];
            GeneralType parameterType = GeneralType.TryInsertTemplateParameters(parameter.Type, templateArguments);

            if (parameterType.Is<PointerType>() &&
                parameter.Definition.Modifiers.Any(v => v.Content == ModifierKeywords.This) &&
                !compiledArgumentExpression.Type.Is<PointerType>())
            {
                compiledArgumentExpression = new CompiledGetReference()
                {
                    Of = compiledArgumentExpression,
                    Type = new PointerType(compiledArgumentExpression.Type),
                    Location = compiledArgumentExpression.Location,
                    SaveValue = true,
                };
            }

            if (!IsAssignable(compiledArgumentExpression, parameterType, out CompiledExpression? assignedArgument, out PossibleDiagnostic? error, out _))
            { Diagnostics.Add(error.ToError(compiledArgumentExpression)); }

            compiledArgumentExpression = assignedArgument;

            using (StackAuto<CompiledFrame> frame = Frames.PushAuto(new CompiledFrame()
            {
                TemplateArguments = templateArguments ?? ImmutableDictionary<string, CompiledTemplateArgument>.Empty,
                IsTemplate = compiledFunction.Definition.IsTemplate,
                TemplateParameters = compiledFunction.Definition.Template?.Parameters ?? ImmutableArray<TemplateParameterDefinition>.Empty,
                CompiledParameters = ImmutableArray<CompiledParameter>.Empty,
                InstructionLabels = ImmutableArray<CompiledLabelDeclaration>.Empty,
                Scopes = new(),
                CurrentReturnType = null,
                IsTopLevel = false,
                IsEnd = false,
            }))
            {
                if (compiledArgumentExpression is CompiledConstantValue meow3
                    && parameter.Definition.DefaultValue is not null
                    && CompileExpression(parameter.Definition.DefaultValue, out CompiledExpression? meow)
                    && meow is CompiledConstantValue meow2
                    && meow3.Value.Equals(meow2.Value))
                {
                    Diagnostics.Add(DiagnosticAt.Hint($"Passed argument is the same as the default value", compiledArgumentExpression));
                }
            }

            CompiledCleanup? compiledCleanup = null;

            if (argument is not null)
            {
                bool typeAllowsTemp = AllowDeallocate(compiledArgumentExpression.Type);

                bool calleeAllowsTemp = parameter.Definition.Modifiers.Contains(ModifierKeywords.Temp);

                bool callerAllowsTemp = StatementCanBeDeallocated(argument, out bool explicitDeallocate);

                if (callerAllowsTemp)
                {
                    if (explicitDeallocate && !calleeAllowsTemp)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate `{compiledArgumentExpression}`: parameter definition does not have a `{ModifierKeywords.Temp}` modifier", argument)); }
                    if (explicitDeallocate && !typeAllowsTemp)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate `{compiledArgumentExpression.Type}`", argument)); }
                }
                else
                {
                    if (explicitDeallocate)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate `{compiledArgumentExpression}`", argument)); }
                }

                if (calleeAllowsTemp && callerAllowsTemp && typeAllowsTemp)
                {
                    CompileCleanup(compiledArgumentExpression.Type, argument.Location, out compiledCleanup);
                }
            }

            result.Add(new CompiledArgument()
            {
                Value = compiledArgumentExpression,
                Type = compiledArgumentExpression.Type,
                Cleanup = compiledCleanup ?? new CompiledCleanup()
                {
                    Location = compiledArgumentExpression.Location,
                    TrashType = compiledArgumentExpression.Type,
                },
                Location = compiledArgumentExpression.Location,
                SaveValue = compiledArgumentExpression.SaveValue,
            });
        }

        int remaining = compiledFunction.Parameters.Length - compiledArgumentExpressions.Length - alreadyPassed;

        ImmutableArray<Scope> savedScopes = Frames.Last.Scopes.ToImmutableArray();
        Frames.Last.Scopes.Clear();
        try
        {
            for (int i = 0; i < remaining; i++)
            {
                CompiledParameter parameter = compiledFunction.Parameters[compiledArgumentExpressions.Length + i + alreadyPassed];
                Expression? argument = parameter.Definition.DefaultValue;
                GeneralType parameterType = GeneralType.TryInsertTemplateParameters(parameter.Type, templateArguments);

                if (argument is null)
                {
                    Diagnostics.Add(DiagnosticAt.Internal($"Can't explain this error", parameter.Definition));
                    return false;
                }

                CompiledExpression? compiledArgument;

                using (StackAuto<CompiledFrame> frame = Frames.PushAuto(new CompiledFrame()
                {
                    TemplateArguments = templateArguments ?? ImmutableDictionary<string, CompiledTemplateArgument>.Empty,
                    IsTemplate = compiledFunction.Definition.IsTemplate,
                    TemplateParameters = compiledFunction.Definition.Template?.Parameters ?? ImmutableArray<TemplateParameterDefinition>.Empty,
                    CompiledParameters = ImmutableArray<CompiledParameter>.Empty,
                    InstructionLabels = ImmutableArray<CompiledLabelDeclaration>.Empty,
                    Scopes = new(),
                    CurrentReturnType = null,
                    IsTopLevel = false,
                    IsEnd = false,
                }))
                {
                    if (!CompileExpression(argument, out compiledArgument, parameterType)) return false;
                }

                if (!IsAssignable(compiledArgument, parameterType, out CompiledExpression? assignedArgument, out PossibleDiagnostic? error, out _))
                { Diagnostics.Add(error.ToError(argument)); }
                compiledArgument = assignedArgument;

                if (!FindSize(compiledArgument.Type, out int argumentSize, out PossibleDiagnostic? argumentSizeError, Settings.RuntimeInfo))
                { Diagnostics.Add(argumentSizeError.ToError(compiledArgument)); }
                else if (!FindSize(parameterType, out int parameterSize, out PossibleDiagnostic? parameterSizeError, Settings.RuntimeInfo))
                { Diagnostics.Add(parameterSizeError.ToError(parameter.Definition)); }
                else if (argumentSize != parameterSize)
                { Diagnostics.Add(DiagnosticAt.Internal($"Bad argument type passed: expected `{parameterType}` ({parameterSize} bytes) passed `{compiledArgument.Type}` ({argumentSize} bytes)", argument)); }

                bool typeAllowsTemp = AllowDeallocate(compiledArgument.Type);

                bool calleeAllowsTemp = parameter.Definition.Modifiers.Contains(ModifierKeywords.Temp);

                bool callerAllowsTemp = StatementCanBeDeallocated(ArgumentExpression.Wrap(argument), out bool explicitDeallocate);

                if (callerAllowsTemp)
                {
                    if (explicitDeallocate && !calleeAllowsTemp)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate `{compiledArgument}`: parameter definition does not have a `{ModifierKeywords.Temp}` modifier", argument)); }
                    if (explicitDeallocate && !typeAllowsTemp)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate `{compiledArgument.Type}`", argument)); }
                }
                else
                {
                    if (explicitDeallocate)
                    { Diagnostics.Add(DiagnosticAt.Warning($"Can not deallocate `{compiledArgument}`", argument)); }
                }

                CompiledCleanup? compiledCleanup = null;
                if (calleeAllowsTemp && callerAllowsTemp && typeAllowsTemp)
                {
                    CompileCleanup(compiledArgument.Type, argument.Location, out compiledCleanup);
                }

                result.Add(new CompiledArgument()
                {
                    Value = compiledArgument,
                    Type = compiledArgument.Type,
                    Cleanup = compiledCleanup ?? new CompiledCleanup()
                    {
                        Location = compiledArgument.Location,
                        TrashType = compiledArgument.Type,
                    },
                    Location = compiledArgument.Location,
                    SaveValue = compiledArgument.SaveValue,
                });
            }
        }
        finally
        {
            Frames.Last.Scopes.AddRange(savedScopes);
        }

        compiledArguments = result.ToImmutable();
        return true;
    }

    bool CompileFunctionCall_External<TFunction>(ImmutableArray<CompiledArgument> arguments, bool saveValue, TFunction compiledFunction, IExternalFunction externalFunction, Location location, [NotNullWhen(true)] out CompiledExpression? compiledStatement)
        where TFunction : ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        //CheckExternalFunctionDeclaration(this, compiledFunction, externalFunction, Diagnostics);

        compiledStatement = new CompiledExternalFunctionCall()
        {
            Function = externalFunction,
            Arguments = arguments,
            Type = compiledFunction.Type,
            Location = location,
            SaveValue = saveValue,
            Declaration = compiledFunction,
        };
        return true;
    }
    bool CompileFunctionCall<TFunction>(Expression caller, ImmutableArray<CompiledExpression> compiledArgumentExpressions, ImmutableArray<ArgumentExpression> argumentExpressions, FunctionQueryResult<TFunction> _callee, [NotNullWhen(true)] out CompiledExpression? compiledStatement)
        where TFunction : ICompiledFunctionDefinition, IExternalFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        (TFunction callee, ImmutableDictionary<string, CompiledTemplateArgument>? templateArguments) = _callee;
        _callee.ReplaceArgumentsIfNeeded(ref compiledArgumentExpressions);

        if (_callee.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
        {
            Frames.LastRef.IsMsilCompatible = false;
        }

        compiledStatement = null;
        SetStatementType(caller, GeneralType.TryInsertTemplateParameters(callee.Type, templateArguments));

        if (!callee.Definition.CanUse(caller.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{callee.ToReadable()}` could not be called due to its protection level", caller)
                .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Function `{callee.ToReadable()}` defined here", callee.Location)));
            return false;
        }

        if (!CompileArguments(argumentExpressions, compiledArgumentExpressions, callee, templateArguments, out ImmutableArray<CompiledArgument> compiledArguments)) return false;

        if (callee.ExternalFunctionName is not null)
        {
            if (ExternalFunctions.TryGet(callee.ExternalFunctionName, out IExternalFunction? externalFunction, out PossibleDiagnostic? exception))
            {
                return CompileFunctionCall_External(compiledArguments, caller.SaveValue, callee, externalFunction, caller.Location, out compiledStatement);
            }

            if (callee.Definition.Block is null)
            {
                Diagnostics.Add(exception.ToError(caller));
                return false;
            }
        }

        if (CompileFunction(callee, templateArguments, out CompiledFrame? functionFrame))
        {
            if (!functionFrame.IsMsilCompatible)
            {
                Frames.LastRef.IsMsilCompatible = false;
            }
        }

        if ((Settings.Optimizations.HasFlag(OptimizationSettings.FunctionEvaluating) || Settings.OptimizationDiagnostics)
            && TryEvaluate(callee, compiledArguments, new EvaluationContext(), out CompiledValue? returnValue, out ImmutableArray<RuntimeStatement2> runtimeStatements, out PossibleDiagnostic? evaluateError))
        {
            //List<CompiledStatement> runtimeStatements2 = new();
            //foreach (var item in runtimeStatements)
            //{
            //    if (!TryExpressionize(item, item, null, out var item2))
            //    {
            //        Diagnostics.Add(DiagnosticAt.FailedOptimization($"Cannot expressionize the value `{item}`", caller));
            //        goto bad;
            //    }
            //    runtimeStatements2.Add(item2);
            //}

            if (runtimeStatements.Length == 0)
            {
                Diagnostics.Add(DiagnosticAt.FailedOptimization($"Meow", caller));
            }
            else if (!returnValue.HasValue)
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Function evaluated with result {TypeKeywords.Void}", caller));
                SetPredictedValue(caller, CompiledValue.Null);
                if (Settings.Optimizations.HasFlag(OptimizationSettings.FunctionEvaluating))
                {
                    compiledStatement = new CompiledMeowExpression()
                    {
                        Location = caller.Location,
                        SaveValue = caller.SaveValue,
                        Type = GeneralType.TryInsertTemplateParameters(callee.Type, templateArguments),
                    };
                    return true;
                }
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Function evaluated with result {returnValue.Value.ToStringValue()}", caller));
                SetPredictedValue(caller, returnValue.Value);
                if (Settings.Optimizations.HasFlag(OptimizationSettings.FunctionEvaluating))
                {
                    compiledStatement = new CompiledConstantValue()
                    {
                        Value = returnValue.Value,
                        Location = caller.Location,
                        SaveValue = caller.SaveValue,
                        Type = GeneralType.TryInsertTemplateParameters(callee.Type, templateArguments),
                    };
                    return true;
                }
            }
        }

        if ((Settings.Optimizations.HasFlag(OptimizationSettings.FunctionInlining) || Settings.OptimizationDiagnostics) &&
            callee.Definition.IsInline)
        {
            CompiledFunction? f = GeneratedFunctions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, callee) && TemplateArgumentsEquals(v.TemplateArguments, templateArguments));
            if (f is not null)
            {
                InlineContext inlineContext = new()
                {
                    Arguments = f.Function.Parameters
                        .Select((value, index) => (value.Identifier, compiledArguments[index]))
                        .ToImmutableDictionary(v => v.Identifier, v => v.Item2),
                };

                if (InlineFunction(f.Body, inlineContext, out CompiledStatement? inlined1, out DiagnosticAt? inlineError))
                {
                    {
                        ImmutableArray<CompiledArgument> volatileArguments =
                            compiledArguments
                            .Where(v => GetStatementComplexity(v.Value).HasFlag(StatementComplexity.Volatile))
                            .ToImmutableArray();
                        int i = 0;
                        foreach (CompiledArgument? item in volatileArguments)
                        {
                            for (int j = i; j < inlineContext.InlinedArguments.Count; j++)
                            {
                                if (Utils.ReferenceEquals(inlineContext.InlinedArguments[j], item))
                                {
                                    i = j;
                                    goto ok;
                                }
                            }
                            Debugger.Break();
                            Diagnostics.Add(DiagnosticAt.FailedOptimization($"Can't inline `{callee.ToReadable()}` because the behavior might change", item));
                            goto bad;
                        ok:;
                        }
                    }

                    foreach (CompiledArgument argument in compiledArguments)
                    {
                        StatementComplexity complexity = GetStatementComplexity(argument.Value);

                        if (complexity.HasFlag(StatementComplexity.Bruh))
                        {
                            //Debugger.Break();
                            Diagnostics.Add(DiagnosticAt.FailedOptimization($"Can't inline `{callee.ToReadable()}` because of this argument", argument));
                            goto bad;
                        }

                        if (complexity.HasFlag(StatementComplexity.Complex))
                        {
                            if (inlineContext.InlinedArguments.Count(v => Utils.ReferenceEquals(v, argument)) > 1)
                            {
                                //Debugger.Break();
                                Diagnostics.Add(DiagnosticAt.FailedOptimization($"Can't inline `{callee.ToReadable()}` because this expression might be complex", argument));
                                goto bad;
                            }
                        }
                    }

                    ControlFlowUsage controlFlowUsage = inlined1 is CompiledBlock _block2 ? FindControlFlowUsage(_block2.Statements) : FindControlFlowUsage(inlined1);
                    if (!callee.ReturnSomething &&
                        controlFlowUsage == ControlFlowUsage.None)
                    {
                        Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Function inlined", caller));
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.FunctionInlining))
                        {
                            compiledStatement = new CompiledDummyExpression()
                            {
                                Statement = inlined1,
                                Location = inlined1.Location,
                                SaveValue = false,
                                Type = VoidType.Void,
                            };
                            return true;
                        }
                    }
                    else if (callee.ReturnSomething &&
                             controlFlowUsage == ControlFlowUsage.None &&
                             inlined1 is CompiledExpression statementWithValue)
                    {
                        Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Function inlined", caller));

                        if (!IsAssignable(statementWithValue, GeneralType.TryInsertTemplateParameters(callee.Type, templateArguments), out CompiledExpression? assignedValue, out PossibleDiagnostic? castError, out _))
                        { Diagnostics.Add(castError.ToError(statementWithValue)); }
                        statementWithValue = assignedValue;

                        if (Settings.Optimizations.HasFlag(OptimizationSettings.FunctionInlining))
                        {
                            statementWithValue.SaveValue = caller.SaveValue;
                            compiledStatement = statementWithValue;
                            return true;
                        }
                    }
                    else
                    {
                        Debugger.Break();
                        Diagnostics.Add(DiagnosticAt.Warning($"Unknown function inline scenario", caller));
                    }

                bad:;
                }
                else
                {
                    // Debugger.Break();
                    //InlineFunction(f.Body, new InlineContext()
                    //{
                    //    Arguments = f.Function.Parameters
                    //        .Select((value, index) => (value.Identifier.Content, compiledArguments[index]))
                    //        .ToImmutableDictionary(v => v.Content, v => v.Item2),
                    //}, out inlined1);
                    Diagnostics.Add(DiagnosticAt.Warning($"Failed to inline `{callee.ToReadable()}`", caller).WithSuberrors(inlineError));
                }
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.FailedOptimization($"Can't inline `{callee.ToReadable()}` because of an internal error", caller));
            }
        }

        compiledStatement = new CompiledFunctionCall()
        {
            Arguments = compiledArguments,
            Function = TemplateInstance.New<ICompiledFunctionDefinition>(callee, templateArguments),
            Location = caller.Location,
            Type = GeneralType.TryInsertTemplateParameters(callee.Type, templateArguments),
            SaveValue = caller.SaveValue,
        };
        return true;
    }

    bool CompileExpression(AnyCallExpression anyCall, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (anyCall.Expression is IdentifierExpression _identifier
            && _identifier.Content == StatementKeywords.Sizeof)
        {
            _identifier.AnalyzedType = TokenAnalyzedType.Keyword;

            if (anyCall.Arguments.Arguments.Length != 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Sizeof}`: required {1} passed {anyCall.Arguments.Arguments.Length}", anyCall));
                return false;
            }

            Expression argument = anyCall.Arguments.Arguments[0];

            if (argument is ArgumentExpression argumentExpression && argumentExpression.Modifier is null)
            {
                argument = argumentExpression.Value;
            }

            TypeInstance templateArgument;

            if (argument is IdentifierExpression identifierExpression)
            {
                templateArgument = new TypeInstanceSimple(identifierExpression.Identifier, identifierExpression.File);
            }
            else if (argument is TemplateIdentifierInstanceExpression templateIdentifierInstanceExpression)
            {
                templateArgument = new TypeInstanceSimple(templateIdentifierInstanceExpression.Identifier, templateIdentifierInstanceExpression.File, templateIdentifierInstanceExpression.TemplateArguments);
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"Expression `{argument}` is not a type", argument));
                return false;
            }

            if (!CompileStatement(templateArgument, out CompiledTypeExpression? compiledTemplateArgument, Diagnostics))
            {
                return false;
            }

            compiledStatement = new CompiledSizeof()
            {
                Of = compiledTemplateArgument,
                Location = argument.Location,
                Type = SizeofStatementType,
                SaveValue = anyCall.SaveValue,
            };
            SetStatementType(anyCall, SizeofStatementType);

            if (expectedType is not null &&
                IsAssignable(compiledStatement, expectedType, out CompiledExpression? assigned, out _, out _))
            {
                compiledStatement = assigned;
            }

            SetStatementType(anyCall, compiledStatement.Type);
            return true;
        }

        ImmutableArray<CompiledExpression> compiledArgumentExpressions;

        PossibleDiagnostic? functionError = null;
        if (anyCall.ToFunctionCall(out FunctionCallExpression? functionCall))
        {
            bool success = true;

            ImmutableArray<CompiledTemplateArgument>? compiledTemplateArguments = null;
            if (functionCall.TemplateArguments?.Arguments is not null)
            {
                if (!CompileExpression(functionCall.TemplateArguments.Arguments, null, out ImmutableArray<CompiledTemplateArgument> compiledTemplateArguments0))
                {
                    success = false;
                }
                else
                {
                    compiledTemplateArguments = compiledTemplateArguments0;
                }
            }

            if (!CompileExpression(functionCall.MethodArguments.Select(v => v.Value), out compiledArgumentExpressions))
            {
                if (GetFunction(GetFunctions(), "function", CompiledFunctionDefinition.ToReadable(functionCall.Identifier.Content, null, null), new FunctionQuery<CompiledFunctionDefinition, object>()
                {
                    ArgumentCount = functionCall.MethodArguments.Length,
                    Arguments = null,
                    RelevantFile = functionCall.File,
                    Identifier = functionCall.Identifier.Content,
                    Converter = v => AnyType.Any, // FIXME why any?
                    AddCompilable = null,
                    ReturnType = null,
                    TemplateArguments = compiledTemplateArguments,
                }, out FunctionQueryResult<CompiledFunctionDefinition>? result2, out _))
                {
                    if (anyCall.Expression is IdentifierExpression _identifier2)
                    { _identifier2.AnalyzedType = TokenAnalyzedType.FunctionName; }

                    if (anyCall.Expression is TemplateIdentifierInstanceExpression _identifier3)
                    { _identifier3.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName; }

                    if (anyCall.Expression is FieldExpression _field)
                    { _field.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName; }

                    SetStatementReference(anyCall, result2);
                    TrySetStatementReference(anyCall.Expression, result2);
                    SetStatementType(anyCall, result2.Function.Type);
                    result2.Function.AddReference(anyCall, functionCall.Identifier.Position);
                }
                return false;
            }

            if (GetFunction(functionCall.Identifier.Content, compiledArgumentExpressions, compiledTemplateArguments, anyCall.File, out FunctionQueryResult<CompiledFunctionDefinition>? result, out functionError, AddCompilable))
            {
                if (anyCall.Expression is IdentifierExpression _identifier2)
                { _identifier2.AnalyzedType = TokenAnalyzedType.FunctionName; }

                if (anyCall.Expression is TemplateIdentifierInstanceExpression _identifier3)
                { _identifier3.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName; }

                if (anyCall.Expression is FieldExpression _field)
                { _field.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName; }

                SetStatementReference(anyCall, result);
                TrySetStatementReference(anyCall.Expression, result);
                SetStatementType(anyCall, result.Function.Type);
                result.Function.AddReference(anyCall, functionCall.Identifier.Position);

                return CompileFunctionCall(functionCall, compiledArgumentExpressions, functionCall.MethodArguments, result, out compiledStatement) && success;
            }

            if (result is not null)
            {
                if (anyCall.Expression is IdentifierExpression _identifier2)
                { _identifier2.AnalyzedType = TokenAnalyzedType.FunctionName; }

                if (anyCall.Expression is TemplateIdentifierInstanceExpression _identifier3)
                { _identifier3.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName; }

                if (anyCall.Expression is FieldExpression _field)
                { _field.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName; }

                SetStatementReference(anyCall, result);
                TrySetStatementReference(anyCall.Expression, result);
                SetStatementType(anyCall, result.Function.Type);
                result.Function.AddReference(anyCall, functionCall.Identifier.Position);

                if (result.Function.Identifier.Equals(functionCall.Identifier.Content))
                {
                    if (result.Multiple && Frames.Last.IsTemplate && (!Frames.Last.IsTemplateInstance || !Frames.Last.AllTemplateArgumentsValid))
                    {
                        //Debugger.Break();
                    }
                    else
                    {
                        Diagnostics.AddRange(functionError?.ToError(anyCall).ReduceNonTelling());
                    }
                    return false;
                }
            }
        }

        if (!CompileExpression(anyCall.Arguments.Arguments.Select(v => v.Value), out compiledArgumentExpressions))
        {
            return false;
        }

        if (!CompileExpression(anyCall.Expression, out CompiledExpression? functionValue))
        {
            Diagnostics.AddRange(functionError?.ToError(anyCall).ReduceNonTelling());
            return false;
        }

        {
            List<CompiledExpression> arguments = new();
            arguments.Add(functionValue);
            arguments.AddRange(compiledArgumentExpressions);
            List<ArgumentExpression> arguments2 = new();
            arguments2.Add(ArgumentExpression.Wrap(anyCall.Expression));
            arguments2.AddRange(anyCall.Arguments.Arguments);

            if (GetOperator(
                "()",
                arguments.ToImmutableArray(),
                anyCall.File,
                out FunctionQueryResult<CompiledOperatorDefinition>? res1,
                out PossibleDiagnostic? err1,
                AddCompilable
            ))
            {
                CompiledOperatorDefinition compiledFunction = res1.Function;
                compiledFunction.AddReference(anyCall);

                return CompileFunctionCall(anyCall, arguments.ToImmutableArray(), arguments2.ToImmutableArray(), res1, out compiledStatement);
            }
        }

        if (!functionValue.Type.Is(out FunctionType? functionType))
        {
            Diagnostics.Add(DiagnosticAt.Error($"This isn't a function", anyCall.Expression));
            Diagnostics.AddRange(functionError?.ToError(anyCall).ReduceNonTelling());
            return false;
        }

        SetStatementType(anyCall, functionType.ReturnType);

        if (anyCall.Arguments.Arguments.Length != functionType.Parameters.Length)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to function `{functionType}`: required {functionType.Parameters.Length} passed {anyCall.Arguments.Arguments.Length}", new Position(anyCall.Arguments.Arguments.As<IPositioned>().DefaultIfEmpty(anyCall.Arguments.Brackets)), anyCall.File));
            Diagnostics.AddRange(functionError?.ToError(anyCall).ReduceNonTelling());
            return false;
        }

        if (!CompileArguments(anyCall.Arguments.Arguments, compiledArgumentExpressions, functionType, out ImmutableArray<CompiledArgument> compiledArguments))
        {
            Diagnostics.AddRange(functionError?.ToError(anyCall).ReduceNonTelling());
            return false;
        }

        Frames.Last.CapturesGlobalVariables = null;
        compiledStatement = new CompiledRuntimeCall()
        {
            Function = functionValue,
            Arguments = compiledArguments,
            Location = anyCall.Location,
            SaveValue = anyCall.SaveValue,
            Type = functionType.ReturnType,
        };
        return true;
    }
    bool CompileExpression(BinaryOperatorCallExpression @operator, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (@operator.Operator.Content is
            "==" or "!=" or "<" or ">" or "<=" or ">=")
        {
            expectedType = null;
        }

        Expression left = @operator.Left;
        Expression right = @operator.Right;

        if (!CompileExpression(left, out CompiledExpression? compiledLeft, expectedType)) return false;
        if (!CompileExpression(right, out CompiledExpression? compiledRight, expectedType)) return false;

        if (compiledLeft.Type is UnknownType || compiledRight.Type is UnknownType || compiledLeft.Type is UnresolvedTemplateType || compiledRight.Type is UnresolvedTemplateType)
        {
            GeneralType _resultType = UnknownType.Instance;
            if (@operator.Operator.Content
                is BinaryOperatorCallExpression.CompLT
                or BinaryOperatorCallExpression.CompGT
                or BinaryOperatorCallExpression.CompLEQ
                or BinaryOperatorCallExpression.CompGEQ
                or BinaryOperatorCallExpression.CompEQ
                or BinaryOperatorCallExpression.CompNEQ)
            {
                if (!GetUsedBy(InternalTypes.Boolean, out GeneralType? booleanType, out _))
                {
                    _resultType = BooleanType;
                }
                else
                {
                    _resultType = booleanType;
                }
            }

            compiledStatement = new CompiledBinaryOperatorCall()
            {
                Operator = @operator.Operator.Content,
                Left = compiledLeft,
                Right = compiledRight,
                Type = _resultType,
                Location = @operator.Location,
                SaveValue = @operator.SaveValue,
            };
            return true;
        }

        ImmutableArray<CompiledExpression> argumentExpressions = ImmutableArray.Create(compiledLeft, compiledRight);
        if (GetOperator(@operator.Operator.Content, argumentExpressions, @operator.File, out FunctionQueryResult<CompiledOperatorDefinition>? result, out PossibleDiagnostic? notFoundError))
        {
            @operator.Operator.AnalyzedType = TokenAnalyzedType.FunctionName;
            result.Function.AddReference(@operator);
            SetStatementReference(@operator, result.Function);

            if (result.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
            {
                Frames.LastRef.IsMsilCompatible = false;
            }

            SetStatementType(@operator, result.Function.Type);

            if (!CompileFunctionCall(@operator, argumentExpressions, @operator.Arguments.ToImmutableArray(ArgumentExpression.Wrap), result, out compiledStatement)) return false;

            return true;
        }
        else if (LanguageOperators.BinaryOperators.Contains(@operator.Operator.Content))
        {
            GeneralType leftType = compiledLeft.Type;
            GeneralType rightType = compiledRight.Type;

            if (leftType.Is(out ReferenceType? lr))
            {
                leftType = lr.To;
            }

            if (rightType.Is(out ReferenceType? rr))
            {
                rightType = rr.To;
            }

            if (leftType is EnumType leftEnumType && rightType is EnumType rightEnumType)
            {
                if (!Utils.ReferenceEquals(leftEnumType.Definition, rightEnumType.Definition))
                {
                    Diagnostics.Add(notFoundError.ToError(@operator.Operator, @operator.File));
                }
                leftType = leftEnumType.Definition.Type;
                rightType = rightEnumType.Definition.Type;
            }

            if (!leftType.TryGetNumericType(out NumericType leftNType) ||
                !rightType.TryGetNumericType(out NumericType rightNType))
            {
                Diagnostics.Add(notFoundError.ToError(@operator.Operator, @operator.File));
                return false;
            }

            if (!FindBitWidth(leftType, out BitWidth leftBitWidth, out PossibleDiagnostic? e1, Settings.RuntimeInfo))
            {
                Diagnostics.Add(e1.ToError(left));
                return false;
            }

            if (!FindBitWidth(rightType, out BitWidth rightBitWidth, out PossibleDiagnostic? e2, Settings.RuntimeInfo))
            {
                Diagnostics.Add(e2.ToError(right));
                return false;
            }

            leftType = PrimitiveType.CreateNumeric(leftNType, leftBitWidth);
            rightType = PrimitiveType.CreateNumeric(rightNType, rightBitWidth);

            if (!CompileExpression(left, out compiledLeft, leftType)) return false;

            if (compiledLeft.Type.Is(out ReferenceType? lr2))
            {
                compiledLeft = new CompiledDereference()
                {
                    Address = compiledLeft,
                    Location = compiledLeft.Location,
                    SaveValue = compiledLeft.SaveValue,
                    Type = lr2.To,
                };
            }
            else if (compiledRight.Type.Is(out ReferenceType? rr2))
            {
                compiledRight = new CompiledDereference()
                {
                    Address = compiledRight,
                    Location = compiledRight.Location,
                    SaveValue = compiledRight.SaveValue,
                    Type = rr2.To,
                };
            }

            if (leftNType != NumericType.Float &&
                rightNType == NumericType.Float)
            {
                compiledLeft = CompiledCast.Wrap(compiledLeft, PrimitiveType.F32);
                leftType = PrimitiveType.F32;
                leftNType = NumericType.Float;
            }

            if (!CompileExpression(right, out compiledRight, rightType)) return false;

            if (leftType.SameAs(PrimitiveTypeKind.F32) &&
                !rightType.SameAs(PrimitiveTypeKind.F32))
            {
                compiledRight = CompiledCast.Wrap(compiledRight, PrimitiveType.F32);
                // rightType = PrimitiveType.F32;
                rightNType = NumericType.Float;
            }

            if ((leftNType is NumericType.Float) != (rightNType is NumericType.Float))
            {
                Diagnostics.Add(notFoundError.ToError(@operator));
                return false;
            }

            GeneralType resultType;

            {
                if (leftType.Is(out PrimitiveType? leftBType) &&
                    rightType.Is(out PrimitiveType? rightBType))
                {
                    bool isFloat =
                        leftBType.Type == PrimitiveTypeKind.F32 ||
                        rightBType.Type == PrimitiveTypeKind.F32;

                    if (!FindBitWidth(leftType, out leftBitWidth, out e1, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(e1.ToError(@operator.Left));
                        return false;
                    }

                    if (!FindBitWidth(rightType, out rightBitWidth, out e2, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(e2.ToError(@operator.Right));
                        return false;
                    }

                    BitWidth bitWidth = MaxBitWidth(leftBitWidth, rightBitWidth);

                    if (!leftBType.TryGetNumericType(out NumericType leftNType1) ||
                        !rightBType.TryGetNumericType(out NumericType rightNType1))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Unknown operator `{leftType}` `{@operator.Operator.Content}` `{rightType}`", @operator.Operator, @operator.File));
                        return false;
                    }
                    NumericType numericType = leftNType1 > rightNType1 ? leftNType1 : rightNType1;

                    PrimitiveType numericResultType = PrimitiveType.CreateNumeric(numericType, bitWidth);

                    switch (@operator.Operator.Content)
                    {
                        case BinaryOperatorCallExpression.CompLT:
                        case BinaryOperatorCallExpression.CompGT:
                        case BinaryOperatorCallExpression.CompLEQ:
                        case BinaryOperatorCallExpression.CompGEQ:
                        case BinaryOperatorCallExpression.CompEQ:
                        case BinaryOperatorCallExpression.CompNEQ:
                            if (!GetUsedBy(InternalTypes.Boolean, out GeneralType? booleanType, out _))
                            {
                                resultType = BooleanType;
                            }
                            else
                            {
                                resultType = booleanType;
                            }
                            break;

                        case BinaryOperatorCallExpression.LogicalOR:
                        case BinaryOperatorCallExpression.LogicalAND:
                        case BinaryOperatorCallExpression.BitwiseAND:
                        case BinaryOperatorCallExpression.BitwiseOR:
                        case BinaryOperatorCallExpression.BitwiseXOR:
                        case BinaryOperatorCallExpression.BitshiftLeft:
                        case BinaryOperatorCallExpression.BitshiftRight:
                            resultType = numericResultType;
                            break;

                        case BinaryOperatorCallExpression.Addition:
                        case BinaryOperatorCallExpression.Subtraction:
                        case BinaryOperatorCallExpression.Multiplication:
                        case BinaryOperatorCallExpression.Division:
                        case BinaryOperatorCallExpression.Modulo:
                            resultType = isFloat ? PrimitiveType.F32 : numericResultType;
                            break;

                        default:
                            return false;
                    }

                    if (compiledLeft.Type.SameAs(resultType) && compiledRight.Type.SameAs(resultType))
                    {
                        resultType = compiledLeft.Type;
                    }
                    else if (@operator.Operator.Content
                            is not BinaryOperatorCallExpression.CompLT
                            and not BinaryOperatorCallExpression.CompGT
                            and not BinaryOperatorCallExpression.CompLEQ
                            and not BinaryOperatorCallExpression.CompGEQ
                            and not BinaryOperatorCallExpression.CompEQ
                            and not BinaryOperatorCallExpression.CompNEQ)
                    {
                        //Diagnostics.Add(DiagnosticAt.Warning($"Failed to infer binary operator result type (`{leftType}` {@operator.Operator} `{rightType}`), using `{resultType}` instead", @operator));
                    }

                    SetStatementType(@operator, resultType);

                    goto OK;
                }
                //else if (leftType.Is(out PointerType? leftPtrType))
                //{
                //    resultType = leftPtrType;
                //}
                //else if (rightType.Is(out PointerType? rightPtrType))
                //{
                //    resultType = rightPtrType;
                //}
                else
                {
                    bool ok = true;

                    if (!leftType.TryGetNumericType(out leftNType))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Type `{leftType}` isn't a numeric type", @operator.Left));
                        ok = false;
                    }

                    if (!rightType.TryGetNumericType(out rightNType))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Type `{rightType}` isn't a numeric type", @operator.Right));
                        ok = false;
                    }

                    if (!FindBitWidth(leftType, out BitWidth leftBitwidth, out PossibleDiagnostic? error, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(error.ToError(@operator.Left));
                        ok = false;
                    }

                    if (!FindBitWidth(rightType, out BitWidth rightBitwidth, out error, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(error.ToError(@operator.Right));
                        ok = false;
                    }

                    if (!ok) { return false; }

                    CompiledValue leftValue = GetInitialValue(leftNType, leftBitwidth);
                    CompiledValue rightValue = GetInitialValue(rightNType, rightBitwidth);

                    if (!TryComputeBinaryOperator(@operator.Operator.Content, leftValue, rightValue, out CompiledValue predictedValue, out PossibleDiagnostic? evaluateError))
                    {
                        Diagnostics.Add(evaluateError.ToError(@operator));
                        return false;
                    }

                    if (!CompileType(predictedValue.Type, out resultType!, out PossibleDiagnostic? typeError))
                    {
                        Diagnostics.Add(typeError.ToError(@operator));
                        return false;
                    }
                }
            }

        OK:

            //if (expectedType is not null
            //    && expectedType.Is<PointerType>()
            //    && resultType.Is<BuiltinType>(out BuiltinType? resBuiltinType)
            //    && resBuiltinType.TryGetNumericType(out NumericType resNumType)
            //    && resNumType is NumericType.SignedInteger or NumericType.UnsignedInteger)
            //{
            //    resultType = expectedType;
            //}

            compiledStatement = new CompiledBinaryOperatorCall()
            {
                Operator = @operator.Operator.Content,
                Left = compiledLeft,
                Right = compiledRight,
                Type = resultType,
                Location = @operator.Location,
                SaveValue = @operator.SaveValue,
            };

            if (expectedType is not null &&
                IsAssignable(compiledStatement, expectedType, out CompiledExpression? assigned, out _, out _))
            {
                compiledStatement = assigned;
            }

            SetStatementType(@operator, compiledStatement.Type);

            if (leftType.Is<PointerType>() && rightType.Is<PointerType>()
                && @operator.Operator.Content is not BinaryOperatorCallExpression.CompEQ and not BinaryOperatorCallExpression.CompNEQ)
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Are you sure?", @operator));
            }
            else if (GetUsedBy(InternalTypes.Boolean, out GeneralType? booleanType, out _)
                && (Utils.ReferenceEquals(leftType, booleanType) || Utils.ReferenceEquals(rightType, booleanType))
                && @operator.Operator.Content is not BinaryOperatorCallExpression.CompEQ and not BinaryOperatorCallExpression.CompNEQ)
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Are you sure?", @operator));
            }

            if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics) &&
                TryCompute(compiledStatement, out CompiledValue evaluated, out _) &&
                evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Operator call evaluated with result {casted}", @operator));
                SetPredictedValue(@operator, casted);
                if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                {
                    compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
                }
            }

            return true;
        }
        else if (@operator.Operator.Content == "=")
        {
            throw new UnreachableException();
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.Error($"Unknown operator `{@operator.Operator.Content}`", @operator.Operator, @operator.File));
            return false;
        }
    }
    bool CompileExpression(UnaryOperatorCallExpression @operator, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (!CompileExpression(@operator.Expression, out CompiledExpression? left)) return false;

        ImmutableArray<CompiledExpression> argumentExpressions = ImmutableArray.Create(left);
        if (GetOperator(@operator.Operator.Content, argumentExpressions, @operator.File, out FunctionQueryResult<CompiledOperatorDefinition>? operatorDefinition, out PossibleDiagnostic? operatorNotFoundError))
        {
            SetStatementReference(@operator, operatorDefinition.Function);
            @operator.Operator.AnalyzedType = TokenAnalyzedType.FunctionName;

            SetStatementType(@operator, operatorDefinition.Function.Type);

            if (operatorDefinition.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
            {
                Frames.LastRef.IsMsilCompatible = false;
            }

            if (!operatorDefinition.Function.Definition.CanUse(@operator.File))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Operator `{operatorDefinition.Function.ToReadable()}` cannot be called due to its protection level", @operator.Operator, @operator.File));
                return false;
            }

            if (UnaryOperatorCallExpression.ParameterCount != operatorDefinition.Function.Definition.ParameterCount)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to operator `{operatorDefinition.Function.ToReadable()}`: required {operatorDefinition.Function.Definition.ParameterCount} passed {UnaryOperatorCallExpression.ParameterCount}", @operator));
                return false;
            }

            if (!CompileArguments(@operator.Arguments.ToImmutableArray(ArgumentExpression.Wrap), argumentExpressions, operatorDefinition.Function, operatorDefinition.TemplateArguments, out ImmutableArray<CompiledArgument> compiledArguments)) return false;

            if (operatorDefinition.Function.ExternalFunctionName is not null)
            {
                if (!ExternalFunctions.TryGet(operatorDefinition.Function.ExternalFunctionName, out IExternalFunction? externalFunction, out PossibleDiagnostic? exception))
                {
                    Diagnostics.Add(exception.ToError(@operator.Operator, @operator.File));
                    return false;
                }

                operatorDefinition.Function.AddReference(@operator);
                return CompileFunctionCall_External(compiledArguments, @operator.SaveValue, operatorDefinition.Function, externalFunction, @operator.Location, out compiledStatement);
            }

            compiledStatement = new CompiledFunctionCall()
            {
                Function = TemplateInstance.New<ICompiledFunctionDefinition>(operatorDefinition.Function, operatorDefinition.TemplateArguments),
                Arguments = compiledArguments,
                Location = @operator.Location,
                SaveValue = @operator.SaveValue,
                Type = operatorDefinition.Function.Type,
            };
            Frames.Last.CapturesGlobalVariables = null;

            if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics) &&
                TryCompute(compiledStatement, out CompiledValue evaluated, out _) &&
                evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Operator call evaluated with result {casted}", @operator));
                SetPredictedValue(@operator, casted);
                if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                {
                    operatorDefinition.Function.AddReference(@operator, true);
                    compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
                    return true;
                }
            }

            operatorDefinition.Function.AddReference(@operator);
            return true;
        }

        if (LanguageOperators.UnaryOperators.Contains(@operator.Operator.Content))
        {
            switch (@operator.Operator.Content)
            {
                case UnaryOperatorCallExpression.LogicalNOT:
                {
                    if (!GetUsedBy(InternalTypes.Boolean, out GeneralType? resultType, out PossibleDiagnostic? booleanTypeError))
                    {
                        resultType = PrimitiveType.U8;
                        Diagnostics.Add(DiagnosticAt.Warning($"Type for booleans not found, using `{resultType}` instead", @operator)
                            .WithSuberrors(booleanTypeError.ToError(@operator)));
                    }

                    if (left.Type.SameAs(resultType))
                    {
                        resultType = left.Type;
                    }

                    compiledStatement = new CompiledUnaryOperatorCall()
                    {
                        Expression = left,
                        Location = @operator.Location,
                        Operator = @operator.Operator.Content,
                        SaveValue = @operator.SaveValue,
                        Type = resultType,
                    };

                    if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics)
                        && TryCompute(compiledStatement, out CompiledValue evaluated, out _)
                        && evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
                    {
                        Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Operator call evaluated with result {casted}", @operator));
                        SetPredictedValue(@operator, casted);
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                        {
                            compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
                        }
                    }

                    return true;
                }
                case UnaryOperatorCallExpression.BinaryNOT:
                {
                    compiledStatement = new CompiledUnaryOperatorCall()
                    {
                        Expression = left,
                        Location = @operator.Location,
                        Operator = @operator.Operator.Content,
                        SaveValue = @operator.SaveValue,
                        Type = left.Type,
                    };

                    if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics) &&
                        TryCompute(compiledStatement, out CompiledValue evaluated, out _) &&
                        evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
                    {
                        Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Operator call evaluated with result {casted}", @operator));
                        SetPredictedValue(@operator, casted);
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                        {
                            compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
                        }
                    }

                    return true;
                }
                case UnaryOperatorCallExpression.UnaryMinus:
                {
                    compiledStatement = new CompiledUnaryOperatorCall()
                    {
                        Expression = left,
                        Location = @operator.Location,
                        Operator = @operator.Operator.Content,
                        SaveValue = @operator.SaveValue,
                        Type = left.Type,
                    };

                    if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics) &&
                        TryCompute(compiledStatement, out CompiledValue evaluated, out _) &&
                        evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
                    {
                        Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Operator call evaluated with result {casted}", @operator));
                        SetPredictedValue(@operator, evaluated);
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                        {
                            compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
                        }
                    }

                    return true;
                }
                case UnaryOperatorCallExpression.UnaryPlus:
                {
                    compiledStatement = new CompiledUnaryOperatorCall()
                    {
                        Expression = left,
                        Location = @operator.Location,
                        Operator = @operator.Operator.Content,
                        SaveValue = @operator.SaveValue,
                        Type = left.Type,
                    };

                    if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics) &&
                        TryCompute(compiledStatement, out CompiledValue evaluated, out _) &&
                        evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
                    {
                        Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Operator call evaluated with result {casted}", @operator));
                        SetPredictedValue(@operator, casted);
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                        {
                            compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
                        }
                    }

                    return true;
                }
                default:
                    throw new UnreachableException();
            }
        }

        Diagnostics.Add(DiagnosticAt.Error($"Unknown operator `{@operator.Operator.Content}`", @operator.Operator, @operator.File).WithSuberrors(operatorNotFoundError.ToError(@operator)));
        return false;
    }
    bool CompileExpression(LambdaExpression lambdaStatement, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        FunctionType? functionType = expectedType as FunctionType;

        ImmutableArray<CompiledParameter>.Builder compiledParameters = ImmutableArray.CreateBuilder<CompiledParameter>();

        for (int i = 0; i < lambdaStatement.Parameters.Length; i++)
        {
            if (!CompileType(lambdaStatement.Parameters[i].Type, out GeneralType? parameterType, Diagnostics))
            {
                return false;
            }

            compiledParameters.Add(new CompiledParameter(parameterType, lambdaStatement.Parameters[i]));
        }

        ImmutableArray<CompiledLabelDeclaration>.Builder localInstructionLabels = ImmutableArray.CreateBuilder<CompiledLabelDeclaration>();

        foreach (InstructionLabelDeclaration instructionLabel in StatementWalker.EnumerateNodes(lambdaStatement.Body, StatementWalkerFilter.FrameOnlyFilter).OfType<InstructionLabelDeclaration>())
        {
            localInstructionLabels.Add(new CompiledLabelDeclaration()
            {
                Definition = instructionLabel,
                Location = instructionLabel.Location,
            });
        }

        using (StackAuto<CompiledFrame> frame = Frames.PushAuto(new CompiledFrame()
        {
            TemplateArguments = Frames.Last.TemplateArguments,
            IsTemplate = Frames.Last.IsTemplate,
            TemplateParameters = Frames.Last.TemplateParameters,
            CompiledParameters = compiledParameters.ToImmutable(),
            InstructionLabels = localInstructionLabels.ToImmutable(),
            Scopes = new(),
            CurrentReturnType = functionType?.ReturnType,
            IsTopLevel = false,
            IsEnd = false,
        }))
        {
            CompiledStatement? _body;
            using (Frames.Last.Scopes.PushAuto(new Scope(ImmutableArray<CompiledVariableConstant>.Empty)))
            {
                if (!CompileStatement(lambdaStatement.Body, out _body)) return false;
            }

            CompiledBlock block;

            if (_body is CompiledBlock _block)
            {
                block = _block;
            }
            else if (_body is CompiledExpression _compiledStatementWithValue)
            {
                if ((frame.Value.CurrentReturnType ?? _compiledStatementWithValue.Type).SameAs(VoidType.Void))
                {
                    _compiledStatementWithValue.SaveValue = false;
                    block = new CompiledBlock()
                    {
                        Location = _body.Location,
                        Statements = ImmutableArray.Create<CompiledStatement>(_compiledStatementWithValue),
                    };

                    if (frame.Value.CurrentReturnType is null)
                    {
                        frame.Value.CurrentReturnType = _compiledStatementWithValue.Type;
                    }
                    else if (!frame.Value.CurrentReturnType.Equals(_compiledStatementWithValue.Type))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Lambda expression value's type ({_compiledStatementWithValue.Type}) doesn't match the return type {frame.Value.CurrentReturnType}", _compiledStatementWithValue));
                    }
                }
                else
                {
                    _compiledStatementWithValue.SaveValue = true;
                    block = new CompiledBlock()
                    {
                        Location = _body.Location,
                        Statements = ImmutableArray.Create<CompiledStatement>(new CompiledReturn()
                        {
                            Location = _body.Location,
                            Value = _compiledStatementWithValue,
                        }),
                    };

                    if (frame.Value.CurrentReturnType is null)
                    {
                        frame.Value.CurrentReturnType = _compiledStatementWithValue.Type;
                    }
                    else if (!frame.Value.CurrentReturnType.Equals(_compiledStatementWithValue.Type))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Lambda expression value's type ({_compiledStatementWithValue.Type}) doesn't match the return type {frame.Value.CurrentReturnType}", _compiledStatementWithValue));
                    }
                }
            }
            else
            {
                block = new CompiledBlock()
                {
                    Location = _body.Location,
                    Statements = ImmutableArray.Create(_body),
                };
            }

            if (!frame.Value.IsMsilCompatible)
            {
                Frames.LastRef.IsMsilCompatible = false;
            }

            ImmutableArray<CapturedLocal>.Builder closureBuilder = ImmutableArray.CreateBuilder<CapturedLocal>(frame.Value.CapturedVariables.Count + frame.Value.CapturedParameters.Count);
            foreach (CompiledParameter item in frame.Value.CapturedParameters)
            {
                closureBuilder.Add(new()
                {
                    ByRef = false,
                    Parameter = item,
                    Variable = null,
                });
            }
            foreach (CompiledVariableDefinition item in frame.Value.CapturedVariables)
            {
                closureBuilder.Add(new()
                {
                    ByRef = false,
                    Parameter = null,
                    Variable = item,
                });
            }
            ImmutableArray<CapturedLocal> closure = closureBuilder.DrainToImmutable();

            functionType = new FunctionType(frame.Value.CurrentReturnType ?? VoidType.Void, functionType?.Parameters ?? frame.Value.CompiledParameters.ToImmutableArray(v => v.Type), !closure.IsEmpty);

            CompiledExpression? allocator = null;
            if (!closure.IsEmpty)
            {
                compiledParameters.Insert(0, new CompiledParameter(PointerType.Any, new ParameterDefinition(
                    ImmutableArray<Token>.Empty,
                    null!,
                    new PhantomToken("closure"),
                    null,
                    null,
                    lambdaStatement.File
                )));

                int closureSize = 0;
                foreach (CapturedLocal? item in closure)
                {
                    if (!FindSize((item.Variable?.Type ?? item.Parameter?.Type)!, out int itemSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(sizeError.ToError((item.Variable?.Location ?? item.Parameter?.Definition.Location)!));
                    }
                    closureSize += itemSize;
                }
                closureSize += PointerSize;
                if (!CompileAllocation(closureSize, lambdaStatement.Location, out allocator)) return false;
                if (!Frames.Last.IsTemplateInstance) lambdaStatement.AllocatorReference = allocator is CompiledFunctionCall cfc ? cfc.Function.Template : null;
            }

            if (!frame.Value.CapturesGlobalVariables.HasValue) Frames.Last.CapturesGlobalVariables = null;
            else if (frame.Value.CapturesGlobalVariables.Value) Frames.Last.CapturesGlobalVariables = true;
            Frames.Last.UsedGlobals.AddRange(frame.Value.UsedGlobals);

            SetStatementType(lambdaStatement, functionType);

            compiledStatement = new CompiledLambda(
                functionType.ReturnType,
                compiledParameters.ToImmutable(),
                block,
                lambdaStatement.Parameters,
                closure,
                lambdaStatement.File
            )
            {
                Location = lambdaStatement.Location,
                SaveValue = lambdaStatement.SaveValue,
                Type = functionType,
                Allocator = allocator,
            };

            return true;
        }
    }
    bool CompileExpression(LiteralExpression literal, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        switch (literal)
        {
            case IntLiteralExpression intLiteral:
            {
                if (expectedType is not null)
                {
                    if (expectedType.SameAs(PrimitiveTypeKind.U8))
                    {
                        if (intLiteral.Value is >= byte.MinValue and <= byte.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((byte)intLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.I8))
                    {
                        if (intLiteral.Value is >= sbyte.MinValue and <= sbyte.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((sbyte)intLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.U16))
                    {
                        if (intLiteral.Value is >= ushort.MinValue and <= ushort.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((ushort)intLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.I16))
                    {
                        if (intLiteral.Value is >= short.MinValue and <= short.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((short)intLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.U32))
                    {
                        SetStatementType(literal, expectedType);
                        compiledStatement = new CompiledConstantValue()
                        {
                            Location = literal.Location,
                            SaveValue = literal.SaveValue,
                            Type = expectedType,
                            Value = new CompiledValue(intLiteral.Value.U32()),
                        };
                        return true;
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.I32))
                    {
                        SetStatementType(literal, expectedType);
                        compiledStatement = new CompiledConstantValue()
                        {
                            Location = literal.Location,
                            SaveValue = literal.SaveValue,
                            Type = expectedType,
                            Value = new CompiledValue((int)intLiteral.Value),
                        };
                        return true;
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.F32))
                    {
                        SetStatementType(literal, expectedType);
                        compiledStatement = new CompiledConstantValue()
                        {
                            Location = literal.Location,
                            SaveValue = literal.SaveValue,
                            Type = expectedType,
                            Value = new CompiledValue((float)intLiteral.Value),
                        };
                        return true;
                    }
                    else if (expectedType.Is<PointerType>())
                    {
                        SetStatementType(literal, expectedType);
                        compiledStatement = new CompiledConstantValue()
                        {
                            Location = literal.Location,
                            SaveValue = literal.SaveValue,
                            Type = expectedType,
                            Value = new CompiledValue((int)intLiteral.Value),
                        };
                        return true;
                    }
                }

                if (!GetLiteralType(LiteralType.Integer, out GeneralType? literalType, out _))
                { literalType = PrimitiveType.I32; }

                SetStatementType(literal, literalType);
                compiledStatement = new CompiledConstantValue()
                {
                    Location = literal.Location,
                    SaveValue = literal.SaveValue,
                    Type = literalType,
                    Value = new CompiledValue((int)intLiteral.Value),
                };
                return true;
            }
            case FloatLiteralExpression floatLiteral:
            {
                if (!GetLiteralType(LiteralType.Float, out GeneralType? literalType, out _))
                { literalType = PrimitiveType.F32; }

                SetStatementType(literal, literalType);
                compiledStatement = new CompiledConstantValue()
                {
                    Location = literal.Location,
                    SaveValue = literal.SaveValue,
                    Type = literalType,
                    Value = new CompiledValue(floatLiteral.Value),
                };
                return true;
            }
            case StringLiteralExpression stringLiteral:
            {
                if (expectedType is not null &&
                    expectedType.Is(out PointerType? pointerType) &&
                    pointerType.To.Is(out ArrayType? arrayType) &&
                    arrayType.Of.SameAs(PrimitiveTypeKind.U8))
                {
                    SetStatementType(literal, expectedType);

                    compiledStatement = null;
                    if (!FindSize(PrimitiveType.U8, out int charSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(sizeError.ToError(literal));
                    }
                    int byteCount = Encoding.UTF8.GetByteCount(stringLiteral.Value);

                    if (!CompileAllocation((1 + byteCount) * charSize, literal.Location, out CompiledExpression? allocator)) return false;

                    compiledStatement = new CompiledString()
                    {
                        Value = stringLiteral.Value,
                        IsUTF8 = true,
                        Location = literal.Location,
                        SaveValue = true,
                        Type = expectedType,
                        Allocator = allocator,
                    };
                    return true;
                }
                else if (expectedType is not null &&
                    expectedType.Is(out PointerType? pointerType2) &&
                    pointerType2.To.Is(out ArrayType? arrayType2) &&
                    arrayType2.Of.SameAs(PrimitiveTypeKind.U16))
                {
                    SetStatementType(literal, expectedType);

                    compiledStatement = null;
                    if (!FindSize(PrimitiveType.Char, out int charSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(sizeError.ToError(literal));
                    }
                    if (!CompileAllocation((1 + stringLiteral.Value.Length) * charSize, literal.Location, out CompiledExpression? allocator)) return false;

                    compiledStatement = new CompiledString()
                    {
                        Value = stringLiteral.Value,
                        IsUTF8 = false,
                        Location = literal.Location,
                        SaveValue = true,
                        Type = expectedType,
                        Allocator = allocator,
                    };
                    return true;
                }
                else if (expectedType is not null &&
                    expectedType.Is(out ArrayType? arrayType3) &&
                    arrayType3.Of.SameAs(PrimitiveTypeKind.U8))
                {
                    SetStatementType(literal, expectedType);

                    compiledStatement = new CompiledStackString()
                    {
                        Value = stringLiteral.Value,
                        IsUTF8 = true,
                        Location = literal.Location,
                        SaveValue = true,
                        Type = arrayType3.Length is null && expectedType is ArrayType ? new ArrayType(arrayType3.Of, new CompiledConstantValue()
                        {
                            Value = CompiledValue.CreateUnsafe(Encoding.UTF8.GetByteCount(stringLiteral.Value) + 1, ArrayLengthType),
                            Type = ArrayLengthType,
                            Location = literal.Location,
                            SaveValue = true,
                        }) : expectedType,
                        IsNullTerminated = !arrayType3.TryGetLength(out int l) || l > Encoding.UTF8.GetByteCount(stringLiteral.Value),
                    };
                    return true;
                }
                else if (expectedType is not null &&
                    expectedType.Is(out ArrayType? arrayType4) &&
                    arrayType4.Of.SameAs(PrimitiveTypeKind.U16))
                {
                    SetStatementType(literal, expectedType);

                    compiledStatement = new CompiledStackString()
                    {
                        Value = stringLiteral.Value,
                        IsUTF8 = false,
                        Location = literal.Location,
                        SaveValue = true,
                        Type = arrayType4.Length is null && expectedType is ArrayType ? new ArrayType(arrayType4.Of, new CompiledConstantValue()
                        {
                            Value = CompiledValue.CreateUnsafe(stringLiteral.Value.Length + 1, ArrayLengthType),
                            Type = ArrayLengthType,
                            Location = literal.Location,
                            SaveValue = true,
                        }) : expectedType,
                        IsNullTerminated = !arrayType4.TryGetLength(out int l) || l > stringLiteral.Value.Length,
                    };
                    return true;
                }
                else
                {
                    compiledStatement = null;

                    if (!GetLiteralType(LiteralType.Char, out GeneralType? charType, out PossibleDiagnostic? charTypeError))
                    {
                        Diagnostics.Add(charTypeError.ToError(literal));
                        return false;
                    }

                    if (!FindSize(charType, out int charSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
                    {
                        Diagnostics.Add(sizeError.ToError(literal));
                        return false;
                    }

                    if (charSize is not 1 and not 2)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Invalid character size {charSize}, expected 1 or 2", literal));
                        return false;
                    }

                    GeneralType stringType = new ArrayType(charType, new CompiledConstantValue()
                    {
                        Value = CompiledValue.CreateUnsafe((charSize == 1 ? Encoding.UTF8.GetByteCount(stringLiteral.Value) : stringLiteral.Value.Length) + 1, ArrayLengthType),
                        Type = ArrayLengthType,
                        Location = literal.Location,
                        SaveValue = true,
                    });
                    //if (!GetLiteralType(LiteralType.String, out GeneralType? stringType, out _))
                    //{
                    //    stringType = new PointerType(new ArrayType(charType, stringLiteral.Value.Length + 1));
                    //}

                    //if (!CompileAllocation((1 + stringLiteral.Value.Length) * charSize, literal.Location, out CompiledExpression? allocator)) return false;

                    SetStatementType(literal, stringType);

                    compiledStatement = new CompiledStackString()
                    {
                        Value = stringLiteral.Value,
                        IsUTF8 = charSize == 1,
                        Location = literal.Location,
                        SaveValue = true,
                        Type = stringType,
                        IsNullTerminated = true,
                    };
                    return true;
                }
            }
            case CharLiteralExpression charLiteral:
            {
                if (expectedType is not null)
                {
                    if (expectedType.SameAs(PrimitiveTypeKind.U8))
                    {
                        if ((int)charLiteral.Value is >= byte.MinValue and <= byte.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((byte)charLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.I8))
                    {
                        if ((int)charLiteral.Value is >= sbyte.MinValue and <= sbyte.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((sbyte)charLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.U16))
                    {
                        SetStatementType(literal, expectedType);
                        compiledStatement = new CompiledConstantValue()
                        {
                            Location = literal.Location,
                            SaveValue = literal.SaveValue,
                            Type = expectedType,
                            Value = new CompiledValue((char)charLiteral.Value),
                        };
                        return true;
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.I16))
                    {
                        if ((int)charLiteral.Value is >= short.MinValue and <= short.MaxValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((short)charLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.U32))
                    {
                        if (charLiteral.Value >= uint.MinValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((uint)charLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.I32))
                    {
                        if (charLiteral.Value >= int.MinValue)
                        {
                            SetStatementType(literal, expectedType);
                            compiledStatement = new CompiledConstantValue()
                            {
                                Location = literal.Location,
                                SaveValue = literal.SaveValue,
                                Type = expectedType,
                                Value = new CompiledValue((int)charLiteral.Value),
                            };
                            return true;
                        }
                    }
                    else if (expectedType.SameAs(PrimitiveTypeKind.F32))
                    {
                        SetStatementType(literal, expectedType);
                        compiledStatement = new CompiledConstantValue()
                        {
                            Location = literal.Location,
                            SaveValue = literal.SaveValue,
                            Type = expectedType,
                            Value = new CompiledValue((float)charLiteral.Value),
                        };
                        return true;
                    }
                }

                if (!GetLiteralType(LiteralType.Char, out GeneralType? literalType, out PossibleDiagnostic? literalTypeError))
                {
                    if (!Settings.SourcePartiallyAvaliable)
                    {
                        Diagnostics.Add(literalTypeError.ToError(literal));
                    }
                    compiledStatement = default;
                    return false;
                }

                if (!FindSize(literalType, out int charSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
                {
                    Diagnostics.Add(sizeError.ToError(literal));
                    compiledStatement = default;
                    return false;
                }

                if (charSize is not 1 and not 2 and not 4)
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Invalid character size {charSize}", literal));
                    compiledStatement = default;
                    return false;
                }

                SetStatementType(literal, literalType);
                compiledStatement = new CompiledConstantValue()
                {
                    Location = literal.Location,
                    SaveValue = literal.SaveValue,
                    Type = literalType,
                    Value = charSize switch
                    {
                        1 => new CompiledValue((byte)charLiteral.Value),
                        2 => new CompiledValue((char)charLiteral.Value),
                        4 => new CompiledValue((uint)charLiteral.Value),
                        _ => throw new UnreachableException(),
                    },
                };
                return true;
            }
            default: throw new UnreachableException();
        }
    }
    bool CompileExpression(TemplateIdentifierInstanceExpression identifier, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (!CompileExpression(identifier.TemplateArguments.Arguments, null, out ImmutableArray<CompiledTemplateArgument> compiledTemplateArguments))
        {
            return false;
        }

        if (GetFunction(identifier.Identifier.Content, expectedType, compiledTemplateArguments, identifier.File, out FunctionQueryResult<CompiledFunctionDefinition>? compiledFunction, out PossibleDiagnostic? functionError, AddCompilable))
        {
            if (compiledFunction.Function.Definition.Block is null)
            {
                functionError = new PossibleDiagnostic($"Cannot take the address of an external function declaration", identifier);
            }
            else
            {
                if (compiledFunction.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
                {
                    Frames.LastRef.IsMsilCompatible = false;
                }

                FunctionType functionType = new(compiledFunction.Function.Type, compiledFunction.Function.Parameters.ToImmutableArray(v => v.Type), false);

                GeneralType v = GeneralType.TryInsertTemplateParameters(functionType, compiledFunction.TemplateArguments);
                if (v is FunctionType w) functionType = w;

                compiledFunction.Function.AddReference(identifier);
                identifier.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName;
                SetStatementReference(identifier, compiledFunction);
                SetStatementType(identifier, functionType);

                if (functionType.AllGenericsDefined())
                {
                    if (CompileFunction(compiledFunction.Function, compiledFunction.TemplateArguments, out CompiledFrame? functionFrame))
                    {
                        if (functionFrame.CapturesGlobalVariables ?? false)
                        {
                            Diagnostics.Add(DiagnosticAt.Warning($"Noo", identifier));
                        }

                        if (!functionFrame.IsMsilCompatible)
                        {
                            Frames.LastRef.IsMsilCompatible = false;
                        }
                    }

                    compiledStatement = new CompiledFunctionReference()
                    {
                        Function = TemplateInstance.New<ICompiledFunctionDefinition>(compiledFunction.Function, compiledFunction.TemplateArguments),
                        Type = functionType,
                        Location = identifier.Location,
                        SaveValue = identifier.SaveValue,
                    };
                    return true;
                }
                else
                {
                    functionError = new PossibleDiagnostic($"To take the address of a template function, all template parameters must be assigned", identifier);
                }
            }
        }

        if (compiledFunction is not null)
        {
            identifier.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName;

            SetStatementReference(identifier, compiledFunction);
            SetStatementType(identifier, compiledFunction.Function.Type);
            compiledFunction.Function.AddReference(identifier);
        }

        Diagnostics.Add(functionError.ToError(identifier));

        return false;
    }
    bool CompileExpression(IdentifierExpression variable, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (variable is IMissingNode)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Incomplete AST", variable, @break: false, isTellingNothing: true));
            return false;
        }

        if (variable.Content.StartsWith('#'))
        {
            compiledStatement = new CompiledConstantValue()
            {
                Value = CompiledValue.CreateUnsafe(PreprocessorVariables.Contains(variable.Content[1..]) ? 1 : 0, BooleanType),
                Type = BooleanType,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            return true;
        }

        if (RegisterKeywords.TryGetValue(variable.Content, out (Register Register, PrimitiveType Type) registerKeyword))
        {
            compiledStatement = new CompiledRegisterAccess()
            {
                Register = registerKeyword.Register,
                Type = registerKeyword.Type,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            return true;
        }

        if (GetConstant(variable.Content, variable.File, out CompiledVariableConstant? constant, out PossibleDiagnostic? constantNotFoundError))
        {
            SetStatementType(variable, constant.Type);
            SetPredictedValue(variable, constant.Value);
            SetStatementReference(variable, constant);
            constant.AddReference(variable);
            variable.AnalyzedType = TokenAnalyzedType.ConstantName;

            if (constant.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
            {
                Frames.LastRef.IsMsilCompatible = false;
            }

            if (constant.Definition.InternalConstantName is not null)
            {
                compiledStatement = new CompiledCompilerVariableAccess()
                {
                    Identifier = constant.Definition.InternalConstantName,
                    Definition = constant,
                    Type = constant.Type,
                    Location = variable.Location,
                    SaveValue = variable.SaveValue,
                };
                return true;
            }
            else
            {
                CompiledValue value = constant.Value;
                GeneralType type = constant.Type;

                if (expectedType is not null &&
                    constant.Value.TryCast(expectedType, out CompiledValue castedValue))
                {
                    value = castedValue;
                    type = expectedType;
                }

                compiledStatement = new CompiledConstantValue()
                {
                    Value = value,
                    Type = type,
                    Location = variable.Location,
                    SaveValue = variable.SaveValue,
                };
                return true;
            }
        }

        if (GetParameter(variable.Content, out CompiledParameter? param, out PossibleDiagnostic? parameterNotFoundError))
        {
            GeneralType paramType = GeneralType.TryInsertTemplateParameters(param.Type, Frames.Last.TemplateArguments);

            if (variable.Content != StatementKeywords.This)
            { variable.AnalyzedType = TokenAnalyzedType.ParameterName; }
            SetStatementReference(variable, param);
            SetStatementType(variable, paramType);
            param.AddReference(variable);

            compiledStatement = new CompiledParameterAccess()
            {
                Parameter = param,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
                Type = paramType,
            };
            return true;
        }

        if (GetVariable(variable.Content, out CompiledVariableDefinition? val, out PossibleDiagnostic? variableNotFoundError))
        {
            variable.AnalyzedType = TokenAnalyzedType.VariableName;
            SetStatementReference(variable, val);
            SetStatementType(variable, val.Type);
            val.AddReference(variable);

            if (val.IsGlobal)
            { Diagnostics.Add(DiagnosticAt.Internal($"Trying to get local variable `{val.Identifier}` but it was compiled as a global variable.", variable)); }

            compiledStatement = new CompiledVariableAccess()
            {
                Variable = val,
                Type = val.Type,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            return true;
        }

        if (Frames.Count > 0 && Frames.Last.TemplateArguments.TryGetValue(variable.Content, out CompiledTemplateArgument? templateArgument))
        {
            SetStatementReference(variable, templateArgument.Definition);

            if (templateArgument is CompiledTemplateArgumentValue templateArgumentValue)
            {
                SetStatementType(variable, PrimitiveType.Create(templateArgumentValue.Value.Type));
                templateArgumentValue.AddReference(variable);

                compiledStatement = new CompiledConstantValue()
                {
                    Value = templateArgumentValue.Value,
                    Type = PrimitiveType.Create(templateArgumentValue.Value.Type),
                    Location = variable.Location,
                    SaveValue = variable.SaveValue,
                };
                return true;
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"Template parameter `{templateArgument.Definition}` is not a value", variable));
                return false;
            }
        }

        if (Frames.Count > 0 && Frames.Last.TemplateParameters.TryGetValue(v => v.Identifier.Content == variable.Content, out TemplateParameterDefinition? templateParameter))
        {
            SetStatementReference(variable, templateParameter);
            variable.AnalyzedType = TokenAnalyzedType.TemplateParameter;

            compiledStatement = new CompiledTemplateParameterAccess()
            {
                Parameter = templateParameter,
                Type = UnknownType.Instance,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            return true;
        }

        if (GenericParameters.Count > 0 && GenericParameters.Last.TryGetValue(v => v.Identifier.Content == variable.Content, out templateParameter))
        {
            SetStatementReference(variable, templateParameter);
            variable.AnalyzedType = TokenAnalyzedType.TemplateParameter;

            compiledStatement = new CompiledTemplateParameterAccess()
            {
                Parameter = templateParameter,
                Type = UnknownType.Instance,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            return true;
        }

        if (!Settings.ExpressionVariables.IsDefault)
        {
            foreach (ExpressionVariable item in Settings.ExpressionVariables)
            {
                if (item.Name != variable.Content) continue;
                variable.AnalyzedType = TokenAnalyzedType.VariableName;
                SetStatementReference(variable, item);
                SetStatementType(variable, item.Type);

                compiledStatement = new CompiledExpressionVariableAccess()
                {
                    Variable = item,
                    Location = variable.Location,
                    SaveValue = variable.SaveValue,
                    Type = item.Type,
                };
                return true;
            }
        }

        if (GetGlobalVariable(variable.Content, variable.File, out CompiledVariableDefinition? globalVariable, out PossibleDiagnostic? globalVariableNotFoundError))
        {
            variable.AnalyzedType = TokenAnalyzedType.VariableName;
            SetStatementReference(variable, globalVariable);
            SetStatementType(variable, globalVariable.Type);
            globalVariable.AddReference(variable);
            Frames.Last.CapturesGlobalVariables = true;

            if (!globalVariable.IsGlobal)
            { Diagnostics.Add(DiagnosticAt.Internal($"Trying to get global variable `{globalVariable.Identifier}` but it was compiled as a local variable.", variable)); }

            CompiledVariableAccess v = new()
            {
                Variable = globalVariable,
                Type = globalVariable.Type,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            Frames.Last.UsedGlobals.Add(v);
            compiledStatement = v;
            return true;
        }

        if (GetFunction(variable.Content, expectedType, null, variable.File, out FunctionQueryResult<CompiledFunctionDefinition>? compiledFunction, out PossibleDiagnostic? functionError, AddCompilable))
        {
            if (compiledFunction.Function.Definition.Block is null)
            {
                functionError = new PossibleDiagnostic($"Cannot take the address of an external function declaration", variable);
            }
            else
            {
                if (compiledFunction.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
                {
                    Frames.LastRef.IsMsilCompatible = false;
                }

                FunctionType functionType = new(compiledFunction.Function.Type, compiledFunction.Function.Parameters.ToImmutableArray(v => v.Type), false);

                GeneralType v = GeneralType.TryInsertTemplateParameters(functionType, compiledFunction.TemplateArguments);
                if (v is FunctionType w) functionType = w;

                compiledFunction.Function.AddReference(variable);
                variable.AnalyzedType = TokenAnalyzedType.FunctionName;
                SetStatementReference(variable, compiledFunction.Function);
                SetStatementType(variable, functionType);

                if (functionType.AllGenericsDefined())
                {
                    if (CompileFunction(compiledFunction.Function, compiledFunction.TemplateArguments, out CompiledFrame? functionFrame))
                    {
                        if (functionFrame.CapturesGlobalVariables ?? false)
                        {
                            Diagnostics.Add(DiagnosticAt.Warning($"Noo", variable));
                        }

                        if (!functionFrame.IsMsilCompatible)
                        {
                            Frames.LastRef.IsMsilCompatible = false;
                        }
                    }

                    compiledStatement = new CompiledFunctionReference()
                    {
                        Function = TemplateInstance.New<ICompiledFunctionDefinition>(compiledFunction.Function, compiledFunction.TemplateArguments),
                        Type = functionType,
                        Location = variable.Location,
                        SaveValue = variable.SaveValue,
                    };
                    return true;
                }
                else
                {
                    functionError = new PossibleDiagnostic($"To take the address of a template function, all template parameters must be assigned", variable);
                }
            }
        }

        if (GetInstructionLabel(variable.Content, out CompiledLabelDeclaration? instructionLabel, out PossibleDiagnostic? instructionLabelError))
        {
            instructionLabel.AddReference(variable);
            SetStatementReference(variable, instructionLabel);
            variable.AnalyzedType = TokenAnalyzedType.InstructionLabel;
            SetStatementType(variable, CompiledLabelDeclaration.Type);

            compiledStatement = new CompiledLabelReference()
            {
                InstructionLabel = instructionLabel,
                Type = CompiledLabelDeclaration.Type,
                Location = variable.Location,
                SaveValue = variable.SaveValue,
            };
            return true;
        }

        for (int i = Frames.Count - 2; i >= 0; i--)
        {
            if (GetParameter(variable.Content, Frames[i], out CompiledParameter? outerParameter, out _))
            {
                variable.AnalyzedType = TokenAnalyzedType.VariableName;
                SetStatementReference(variable, outerParameter);
                SetStatementType(variable, outerParameter.Type);
                outerParameter.AddReference(variable);

                compiledStatement = new CompiledParameterAccess()
                {
                    Parameter = outerParameter,
                    Type = outerParameter.Type,
                    Location = variable.Location,
                    SaveValue = variable.SaveValue,
                };
                for (int j = i + 1; j < Frames.Count; j++)
                {
                    Frames[j].CapturedParameters.Add(outerParameter);
                }
                return true;
            }

            if (GetVariable(variable.Content, Frames[i], out CompiledVariableDefinition? outerLocal, out _))
            {
                variable.AnalyzedType = TokenAnalyzedType.VariableName;
                SetStatementReference(variable, outerLocal);
                SetStatementType(variable, outerLocal.Type);
                outerLocal.AddReference(variable);

                if (outerLocal.IsGlobal)
                { Diagnostics.Add(DiagnosticAt.Internal($"Trying to get local variable `{outerLocal.Identifier}` but it was compiled as a global variable.", variable)); }

                compiledStatement = new CompiledVariableAccess()
                {
                    Variable = outerLocal,
                    Type = outerLocal.Type,
                    Location = variable.Location,
                    SaveValue = variable.SaveValue,
                };
                for (int j = i + 1; j < Frames.Count; j++)
                {
                    Frames[j].CapturedVariables.Add(outerLocal);
                }
                return true;
            }

            if (Frames[i].IsEnd) break;
        }

        Diagnostics.AddRange(DiagnosticAt.Error($"Symbol `{variable.Content}` not found", variable, ignoreOnPartialSource: true, isTellingNothing: true)
            .WithSuberrors(
                constantNotFoundError.ToError(variable),
                parameterNotFoundError.ToError(variable),
                variableNotFoundError.ToError(variable),
                globalVariableNotFoundError.ToError(variable),
                functionError.ToError(variable),
                instructionLabelError.ToError(variable)
            )
            .ReduceNonTelling());
        return false;
    }
    bool CompileExpression(GetReferenceExpression addressGetter, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (!CompileExpression(addressGetter.Expression, out CompiledExpression? of)) return false;

        compiledStatement = new CompiledGetReference()
        {
            Of = of,
            Type = new PointerType(of.Type),
            Location = addressGetter.Location,
            SaveValue = addressGetter.SaveValue,
        };
        return true;
    }
    bool CompileExpression(DereferenceExpression pointer, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (!CompileExpression(pointer.Expression, out CompiledExpression? to)) return false;

        GeneralType addressType = to.Type;
        if (!addressType.Is(out PointerType? pointerType))
        {
            Diagnostics.Add(DiagnosticAt.Error($"This isn't a pointer", pointer.Expression));
            return false;
        }

        compiledStatement = new CompiledDereference()
        {
            Address = to,
            Type = pointerType.To,
            Location = pointer.Location,
            SaveValue = pointer.SaveValue,
        };
        return true;
    }
    bool CompileInitialization(CompiledTypeExpression objectType, InitializationExpression? initialization, [NotNullWhen(true)] out ImmutableArray<CompiledInitializationItem> compiledInitialization)
    {
        compiledInitialization = ImmutableArray<CompiledInitializationItem>.Empty;

        if (initialization is null)
        {
            return true;
        }

        CompiledStructTypeExpression structTypeExpression;
        if (objectType.Is(out CompiledPointerTypeExpression? pointerTypeExpression))
        {
            if (pointerTypeExpression.To.Is(out CompiledStructTypeExpression? structTypeExpression1))
            {
                structTypeExpression = structTypeExpression1;
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"Object initialization is not valid on type `{pointerTypeExpression.To}`", initialization));
                return false;
            }
        }
        else if (objectType.Is(out CompiledStructTypeExpression? structTypeExpression0))
        {
            structTypeExpression = structTypeExpression0;
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.Error($"Object initialization is not valid on type `{objectType}`", initialization));
            return false;
        }

        if (!CompileType(structTypeExpression, out GeneralType? _structType, out PossibleDiagnostic? typeError0))
        {
            Diagnostics.Add(typeError0.ToError(structTypeExpression));
            return false;
        }

        if (!_structType.Is(out StructType? structType))
        {
            throw new UnreachableException();
        }

        return CompileInitialization(structType, initialization, out compiledInitialization);
    }
    bool CompileInitialization(GeneralType objectType, InitializationExpression? initialization, [NotNullWhen(true)] out ImmutableArray<CompiledInitializationItem> compiledInitialization)
    {
        compiledInitialization = ImmutableArray<CompiledInitializationItem>.Empty;
        if (initialization is null)
            return true;

        StructType structType;
        if (objectType.Is(out PointerType? pointerTypeExpression))
        {
            if (pointerTypeExpression.To.Is(out StructType? structType1))
            {
                structType = structType1;
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"Object initialization is not valid on type `{pointerTypeExpression.To}`", initialization));
                return false;
            }
        }
        else if (objectType.Is(out StructType? structType0))
        {
            structType = structType0;
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.Error($"Object initialization is not valid on type `{objectType}`", initialization));
            return false;
        }

        return CompileInitialization(structType, initialization, out compiledInitialization);
    }
    bool CompileInitialization(StructType structType, InitializationExpression? initialization, [NotNullWhen(true)] out ImmutableArray<CompiledInitializationItem> compiledInitialization)
    {
        compiledInitialization = ImmutableArray<CompiledInitializationItem>.Empty;
        if (initialization is null) return true;

        initialization.CompiledType = structType;

        ImmutableArray<CompiledInitializationItem>.Builder result = ImmutableArray.CreateBuilder<CompiledInitializationItem>(initialization.Values.Length);

        foreach (InitializationExpressionItem item in initialization.Values)
        {
            if (!structType.GetField(item.MemberIdentifier.Content, out CompiledField? _field, out PossibleDiagnostic? fieldError))
            {
                Diagnostics.Add(fieldError.ToError(item.MemberIdentifier, item.File));
                continue;
            }

            SetStatementReference(item, _field);
            _field.AddReference(new IdentifierExpression(item.MemberIdentifier, item.File));

            GeneralType type = GeneralType.InsertTemplateParameters(_field.Type, structType.TemplateArguments);

            if (!CompileExpression(item.Value, out CompiledExpression? _value, type)) continue;

            if (!IsAssignable(_value, type, out _value, out PossibleDiagnostic? castError2, out _))
            {
                Diagnostics.Add(castError2.ToError(item.Value));
            }

            CompiledInitializationItem compiledItem = new()
            {
                Field = _field,
                Location = item.Location,
                Value = _value,
                IsCompoundAssignment = false,
            };
            result.Add(compiledItem);
        }

        compiledInitialization = result.DrainToImmutable();
        return true;
    }
    bool CompileExpression(NewInstanceExpression newInstance, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;
        if (!CompileStatement(newInstance.Type, out CompiledTypeExpression? instanceType, Diagnostics))
        {
            return false;
        }

        if (!CompileInitialization(instanceType, newInstance.Initialization, out ImmutableArray<CompiledInitializationItem> initialization))
        {
            return false;
        }

        switch (instanceType)
        {
            case CompiledPointerTypeExpression pointerType:
            {
                if (!CompileAllocation(pointerType.To, out compiledStatement))
                { return false; }

                if (!CompileType(instanceType, out GeneralType? compiledType, out PossibleDiagnostic? typeError, true))
                {
                    Diagnostics.Add(typeError.ToError(instanceType));
                    return false;
                }

                SetStatementType(newInstance.Type, compiledType);
                SetStatementType(newInstance.Type, pointerType);
                SetStatementType(newInstance, compiledType);

                if (!initialization.IsEmpty) throw new NotImplementedException();

                compiledStatement = new CompiledReinterpretation()
                {
                    Value = compiledStatement,
                    TypeExpression = instanceType,
                    Type = compiledType,
                    Location = compiledStatement.Location,
                    SaveValue = compiledStatement.SaveValue,
                };
                return true;
            }

            case CompiledStructTypeExpression structType:
            {
                if (!CompileType(structType, out GeneralType? compiledType, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(structType));
                    return false;
                }

                SetStatementType(newInstance.Type, compiledType);
                SetStatementType(newInstance.Type, structType);
                SetStatementType(newInstance, compiledType);
                structType.Struct.AddReference(newInstance.Type);

                compiledStatement = new CompiledStackAllocation()
                {
                    Type = compiledType,
                    TypeExpression = structType,
                    Location = newInstance.Location,
                    SaveValue = newInstance.SaveValue,
                    Initialization = initialization,
                };
                return true;
            }

            default:
            {
                if (!CompileType(instanceType, out GeneralType? compiledType, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(instanceType));
                    return false;
                }

                SetStatementType(newInstance.Type, compiledType);
                SetStatementType(newInstance.Type, instanceType);
                SetStatementType(newInstance, compiledType);

                compiledStatement = new CompiledStackAllocation()
                {
                    Type = compiledType,
                    TypeExpression = instanceType,
                    Location = newInstance.Location,
                    SaveValue = newInstance.SaveValue,
                    Initialization = initialization,
                };
                return true;
            }
        }
    }
    bool CompileExpression(ConstructorCallExpression constructorCall, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;
        if (!CompileType(constructorCall.Type, out GeneralType? instanceType, Diagnostics))
        {
            return false;
        }

        if (!CompileExpression(constructorCall.Arguments.Arguments, out ImmutableArray<CompiledExpression> compiledArgumentExpressions))
        {
            return false;
        }

        if (!CompileExpression(constructorCall.ToInstantiation(), out CompiledExpression? compiledObjectExpression))
        {
            return false;
        }

        StructType? structType;

        ImmutableArray<CompiledExpression> arguments;
        ImmutableArray<CompiledExpression>.Builder argumentsBuilder = ImmutableArray.CreateBuilder<CompiledExpression>();

        if (compiledObjectExpression.Type.Is(out PointerType? pointerType))
        {
            if (!pointerType.To.Is<StructType>(out structType))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Invalid type `{compiledObjectExpression}` used for constructor", compiledObjectExpression));
                return false;
            }
            argumentsBuilder.Add(compiledObjectExpression);
        }
        else if (compiledObjectExpression.Type.Is(out structType))
        {
            argumentsBuilder.Add(new CompiledGetReference()
            {
                Of = compiledObjectExpression,
                Type = new PointerType(structType),
                Location = compiledObjectExpression.Location,
                SaveValue = compiledObjectExpression.SaveValue,
            });
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.Error($"Invalid type `{compiledObjectExpression}` used for constructor", compiledObjectExpression));
            return false;
        }

        argumentsBuilder.AddRange(compiledArgumentExpressions);
        arguments = argumentsBuilder.ToImmutable();

        if (!GetGeneralFunction(structType, arguments, BuiltinFunctionIdentifiers.Initializer, constructorCall.File, out FunctionQueryResult<CompiledGeneralFunctionDefinition>? initializer, out PossibleDiagnostic? error, AddCompilable))
        {
            Diagnostics.Add(error.ToError(constructorCall.Type, constructorCall.File));
            return false;
        }

        initializer.ReplaceArgumentsIfNeeded(ref arguments);

        if (initializer.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
        {
            Frames.LastRef.IsMsilCompatible = false;
        }

        initializer.Function.AddReference(constructorCall, constructorCall.Type.Location);
        SetStatementReference(constructorCall, initializer.Function);

        SetStatementType(constructorCall, initializer.Function.Type);

        if (!initializer.Function.Definition.CanUse(constructorCall.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Constructor `{initializer.Function.ToReadable()}` could not be called due to its protection level", constructorCall.Type, constructorCall.File)
                .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Constructor `{initializer.Function.ToReadable()}` defined here", initializer.Function.Location)));
            return false;
        }

        if (!CompileExpression(constructorCall.ToInstantiation(), out CompiledExpression? _object)) return false;
        if (!CompileArguments(constructorCall.Arguments.Arguments, compiledArgumentExpressions, initializer.Function, initializer.TemplateArguments, out ImmutableArray<CompiledArgument> compiledArguments, 1)) return false;
        if (!CompileInitialization(structType, constructorCall.Initialization, out ImmutableArray<CompiledInitializationItem> initialization)) return false;

        compiledStatement = new CompiledConstructorCall()
        {
            Arguments = compiledArguments,
            Function = TemplateInstance.New(initializer),
            Object = _object,
            Initialization = initialization,
            Location = constructorCall.Location,
            SaveValue = constructorCall.SaveValue,
            Type = instanceType,
        };
        return true;
    }
    bool CompileExpression(FieldExpression field, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        PossibleDiagnostic? enumError = null;
        if (field.Object is IdentifierExpression objectIdentifier
            && GetEnum(objectIdentifier.Identifier.Content, objectIdentifier.File, out CompiledEnum? @enum, out enumError))
        {
            SetStatementReference(objectIdentifier, @enum);
            @enum.AddReference(objectIdentifier);
            objectIdentifier.Identifier.AnalyzedType = TokenAnalyzedType.Enum;

            if (field.Identifier is IMissingNode)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Incomplete AST", field.Identifier, field.File, @break: false, isTellingNothing: true));
                return false;
            }

            foreach (CompiledEnumMember member in @enum.Members)
            {
                if (member.Identifier == field.Identifier.Content)
                {
                    field.Identifier.AnalyzedType = TokenAnalyzedType.EnumMember;
                    SetStatementReference(field, member);
                    member.AddReference(field, field.Identifier.Position);
                    compiledStatement = new CompiledEnumMemberAccess()
                    {
                        EnumMember = member,
                        Location = field.Location,
                        SaveValue = field.SaveValue,
                        Type = new EnumType(@enum),
                    };
                    return true;
                }
            }

            Diagnostics.Add(DiagnosticAt.Error($"Enum member `{field.Identifier}` doesn't exists in enum `{@enum.Identifier}`", field.Identifier, field.File)
                .WithRelatedInfo(new DiagnosticRelatedInformationAt($"Enum `{@enum.Identifier}` defined here", @enum.Location)));
            return false;
        }

        if (!CompileExpression(field.Object, out CompiledExpression? prev))
        {
            if (enumError is not null) Diagnostics.Add(enumError.ToError(field));
            return false;
        }

        if (field.Identifier is IMissingNode)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Incomplete AST", field.Identifier, field.File, @break: false, isTellingNothing: true));
            return false;
        }

        GeneralType prevType = prev.Type;

        while (prevType.Is(out IReferenceType? referenceType))
        {
            prevType = referenceType.To;
        }

        if (!prevType.Is(out StructType? structType))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Type `{prevType}` doesn't have any fields", field.Identifier, field.File, ignoreOnPartialSource: prevType.Equals(UnknownType.Instance)));
            return false;
        }

        if (!structType.GetField(field.Identifier.Content, out CompiledField? compiledField, out PossibleDiagnostic? fieldError))
        {
            if (GetFunction(
                new()
                {
                    Compiled = CompiledFunctions.Where(v => Utils.ReferenceEquals(v.Context, structType.Struct)),
                    Compilable = CompilableFunctions.Where(v => Utils.ReferenceEquals(v.Template.Context, structType.Struct)),
                },
                "function",
                CompiledFunctionDefinition.ToReadable(field.Identifier.Content, null, null),
                FunctionQuery.Create<CompiledFunctionDefinition>(field.Identifier.Content, relevantFile: field.File) with
                {
                    Object = new ReferenceType(prevType),
                },
                out FunctionQueryResult<CompiledFunctionDefinition>? methodResult,
                out PossibleDiagnostic? methodError
            ))
            {
                if (methodResult.Function.Definition.Block is null)
                {
                    methodError = new PossibleDiagnostic($"Cannot take the address of an external function declaration", new Location(field.Identifier.Position, field.File));
                    return false;
                }
                else
                {
                    if (methodResult.Function.Definition.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
                    {
                        Frames.LastRef.IsMsilCompatible = false;
                    }

                    GeneralType functionType = GeneralType.TryInsertTemplateParameters(new FunctionType(methodResult.Function.Type, methodResult.Function.Parameters.ToImmutableArray(v => v.Type), false), methodResult.TemplateArguments);

                    if (functionType.AllGenericsDefined())
                    {
                        field.Identifier.AnalyzedType = TokenAnalyzedType.FunctionName;
                        SetStatementType(field, functionType);
                        SetStatementReference(field, methodResult.Function);
                        methodResult.Function.AddReference(field, field.Identifier.Position);

                        Diagnostics.Add(DiagnosticAt.Warning($"This will take the raw address of `{methodResult.Function.ToReadable()}` without saving the reference to the object", new Location(field.Identifier.Position, field.File)));
                        compiledStatement = new CompiledFunctionReference()
                        {
                            Function = TemplateInstance.New<ICompiledFunctionDefinition>(methodResult.Function, methodResult.TemplateArguments),
                            Type = functionType,
                            Location = field.Location,
                            SaveValue = field.SaveValue,
                        };
                        return true;
                    }
                    else
                    {
                        methodError = new PossibleDiagnostic($"Cannot take the address of a template function", field);
                    }
                }
            }

            Diagnostics.Add(fieldError.ToError(field.Identifier, field.File));
            return false;
        }

        field.Identifier.AnalyzedType = TokenAnalyzedType.FieldName;
        SetStatementType(field, compiledField.Type);
        SetStatementReference(field, compiledField);
        compiledField.AddReference(field, field.Identifier.Position);

        compiledStatement = new CompiledFieldAccess()
        {
            Field = compiledField,
            Object = prev,
            Location = field.Location,
            SaveValue = field.SaveValue,
            Type = GeneralType.TryInsertTemplateParameters(compiledField.Type, structType.TemplateArguments),
        };
        return true;
    }
    bool CompileExpression(IndexCallExpression index, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (!CompileExpression(index.Object, out CompiledExpression? baseStatement)) return false;
        if (!CompileExpression(index.Index, out CompiledExpression? indexStatement)) return false;

        if (GetIndexGetter(baseStatement, indexStatement, index.File, out FunctionQueryResult<CompiledFunctionDefinition>? indexer, out PossibleDiagnostic? notFoundError, AddCompilable))
        {
            indexer.Function.AddReference(index, index.Location);
            SetStatementReference(index, indexer.Function);

            return CompileFunctionCall(index, ImmutableArray.Create(baseStatement, indexStatement), ImmutableArray.Create(ArgumentExpression.Wrap(index.Object), index.Index), indexer, out compiledStatement);
        }

        if (baseStatement.Type.Is(out ArrayType? arrayType))
        {
            if (TryCompute(indexStatement, out CompiledValue computedIndexData, out _))
            {
                SetPredictedValue(index.Index, computedIndexData);

                if (computedIndexData < 0 || (arrayType.TryGetLength(out int l) && computedIndexData >= l))
                { Diagnostics.Add(DiagnosticAt.Warning($"Index out of range", index.Index)); }
            }

            compiledStatement = new CompiledElementAccess()
            {
                Base = baseStatement,
                Index = indexStatement,
                Type = arrayType.Of,
                Location = index.Location,
                SaveValue = index.SaveValue,
            };
            return true;
        }

        PossibleDiagnostic? indexerError = new($"Type `{baseStatement.Type.FinalValue}` is not an array", baseStatement);

        if (baseStatement.Type.Is(out IReferenceType? refType))
        {
            if (refType.To.Is(out arrayType))
            {
                compiledStatement = new CompiledElementAccess()
                {
                    Base = baseStatement,
                    Index = indexStatement,
                    Type = arrayType.Of,
                    Location = index.Location,
                    SaveValue = index.SaveValue,
                };
                return true;
            }

            indexerError = new PossibleDiagnostic($"Type `{refType.To.FinalValue}` is not an array", baseStatement);
        }

        if (baseStatement.Type is UnknownType)
        {
            compiledStatement = new CompiledElementAccess()
            {
                Base = baseStatement,
                Index = indexStatement,
                Type = UnknownType.Instance,
                Location = index.Location,
                SaveValue = index.SaveValue,
            };
            return true;
        }

        Diagnostics.Add(indexerError.ToError(index));
        Diagnostics.Add(DiagnosticAt.Error($"Index getter for type `{baseStatement.Type}` not found", index, ignoreOnPartialSource: true, isTellingNothing: true).WithSuberrors(baseStatement.Type.SameAs(AnyType.Any) ? null : notFoundError.ToError(index)));
        return false;
    }
    bool CompileExpression(ArgumentExpression modifiedStatement, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        if (modifiedStatement.Modifier is null) return CompileExpression(modifiedStatement.Value, out compiledStatement, expectedType);

        return modifiedStatement.Modifier.Content switch
        {
            ModifierKeywords.Temp => CompileExpression(modifiedStatement.Value, out compiledStatement, expectedType),
            _ => throw new UnreachableException(modifiedStatement.Modifier.Content),
        };
    }
    bool CompileExpression(ListExpression listValue, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;
        GeneralType? itemType = (expectedType as ArrayType)?.Of;

        ImmutableArray<CompiledExpression>.Builder result = ImmutableArray.CreateBuilder<CompiledExpression>(listValue.Values.Length);
        for (int i = 0; i < listValue.Values.Length; i++)
        {
            if (!CompileExpression(listValue.Values[i], out CompiledExpression? item, itemType)) return false;

            if (itemType is null)
            {
                itemType = item.Type;
            }
            else if (!item.Type.Equals(itemType))
            {
                Diagnostics.Add(DiagnosticAt.Error($"List element at index {i} should be a {itemType} and not {item.Type}", item));
            }

            result.Add(item);
        }

        if (itemType is null)
        {
            Diagnostics.Add(DiagnosticAt.Warning($"Could not infer the list element type", listValue));
            itemType = UnknownType.Instance;
        }

        ArrayType type = new(itemType, new CompiledConstantValue()
        {
            Value = CompiledValue.CreateUnsafe(listValue.Values.Length, ArrayLengthType),
            Type = ArrayLengthType,
            Location = listValue.Location,
            SaveValue = true,
        });

        compiledStatement = new CompiledList()
        {
            Values = result.ToImmutable(),
            Type = type,
            Location = listValue.Location,
            SaveValue = listValue.SaveValue,
        };
        return true;
    }
    bool CompileExpression(PackExpression expression, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        ImmutableArray<CompiledExpression>.Builder result = ImmutableArray.CreateBuilder<CompiledExpression>(expression.Values.Length);
        int size = 0;
        for (int i = 0; i < expression.Values.Length; i++)
        {
            if (!CompileExpression(expression.Values[i], out CompiledExpression? item)) return false;
            if (!FindSize(item.Type, out int itemSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
            {
                Diagnostics.Add(sizeError.ToError(item));
                continue;
            }
            size += itemSize;
            result.Add(item);
        }

        compiledStatement = new CompiledPack()
        {
            Values = result.ToImmutable(),
            Type = SetStatementType(expression, new ArrayType(PrimitiveType.U8, new CompiledConstantValue()
            {
                Value = CompiledValue.CreateUnsafe(size, ArrayLengthType),
                Type = ArrayLengthType,
                Location = expression.Location,
                SaveValue = true,
            })),
            Location = expression.Location,
            SaveValue = expression.SaveValue,
        };
        return true;
    }
    bool CompileExpression(ReinterpretExpression reinterpret, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;

        if (!CompileType(reinterpret.Type, out GeneralType? targetType, Diagnostics))
        {
            return false;
        }

        if (!CompileExpression(reinterpret.PrevStatement, out CompiledExpression? value, targetType)) return false;

        if (value.Type is PointerType statementPointerType
            && targetType is PointerType targetPointerType
            && targetPointerType.To is ArrayType targetArrayPointerType
            && targetArrayPointerType.Length is null
            && FindSize(statementPointerType.To, out int size1, out _, Settings.RuntimeInfo)
            && FindSize(targetArrayPointerType.Of, out int size2, out _, Settings.RuntimeInfo)
            && size1 % size2 == 0)
        {
            targetType = new PointerType(new ArrayType(targetArrayPointerType.Of, new CompiledConstantValue()
            {
                Value = CompiledValue.CreateUnsafe(size1 / size2, ArrayLengthType),
                Type = ArrayLengthType,
                Location = reinterpret.Type.Location,
                SaveValue = true,
            }));
        }

        if (value.Type is ArrayType statementArrayType
            && targetType is ArrayType targetArrayType
            && statementArrayType.Length is not null
            && targetArrayType.Length is null)
        {
            targetType = statementArrayType;
        }

        SetStatementType(reinterpret, targetType);
        SetStatementType(reinterpret.Type, targetType);

        if (!FindSize(targetType, out int targetSize, out PossibleDiagnostic? sizeError, Settings.RuntimeInfo))
        {
            Diagnostics.Add(sizeError.ToError(reinterpret.Type));
        }
        else if (!FindSize(value.Type, out int valueSize, out sizeError, Settings.RuntimeInfo))
        {
            Diagnostics.Add(sizeError.ToError(value));
        }
        else if (targetSize != valueSize)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Cannot reinterpret type {value.Type} ({valueSize} bytes) as {targetType} ({targetSize} bytes)", reinterpret));
        }

        if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating)
            && value is CompiledConstantValue constantValue
            && targetType.Is(out PrimitiveType? primitiveType))
        {
            compiledStatement = new CompiledConstantValue()
            {
                Value = CompiledValue.CreateUnsafe(constantValue.Value.I32, primitiveType.RuntimeType),
                Type = targetType,
                Location = reinterpret.Location,
                SaveValue = reinterpret.SaveValue,
            };
            return true;
        }

        compiledStatement = new CompiledReinterpretation()
        {
            Value = value,
            TypeExpression = CompiledTypeExpression.CreateAnonymous(targetType, reinterpret.Type),
            Type = targetType,
            Location = reinterpret.Location,
            SaveValue = reinterpret.SaveValue,
        };
        return true;
    }
    bool CompileExpression(ManagedTypeCastExpression typeCast, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        compiledStatement = null;
        if (!CompileStatement(typeCast.Type, out CompiledTypeExpression? targetTypeExpression, Diagnostics))
        {
            return false;
        }

        if (!CompileType(targetTypeExpression, out GeneralType? targetType, out PossibleDiagnostic? typeError))
        {
            Diagnostics.Add(typeError.ToError(targetTypeExpression));
            return false;
        }

        SetStatementType(typeCast, targetType);

        if (!CompileExpression(typeCast.Expression, out CompiledExpression? prev, targetType)) return false;

        if (prev.Type.Equals(targetType))
        {
            //Diagnostics.Add(DiagnosticAt.Hint($"Redundant type conversion", typeCast.Type));
            compiledStatement = prev;
            return true;
        }

        if ((Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics)
            && targetType.Is(out PrimitiveType? targetPrimitiveType)
            && TryComputeSimple(typeCast.Expression, out CompiledValue prevValue)
            && prevValue.TryCast(targetPrimitiveType.RuntimeType, out CompiledValue castedValue))
        {
            Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Type cast evaluated, converting {prevValue} ({prevValue.Type}) to {castedValue} ({castedValue.Type})", typeCast));
            if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
            {
                compiledStatement = new CompiledConstantValue()
                {
                    Value = castedValue,
                    Type = targetPrimitiveType,
                    Location = typeCast.Location,
                    SaveValue = typeCast.SaveValue,
                };
                return true;
            }
        }

        // f32 -> i32
        if (prev.Type.SameAs(PrimitiveTypeKind.F32) &&
            targetType.SameAs(PrimitiveTypeKind.I32))
        {
            compiledStatement = new CompiledCast()
            {
                Value = prev,
                Type = targetType,
                TypeExpression = targetTypeExpression,
                Allocator = null,
                Location = typeCast.Location,
                SaveValue = typeCast.SaveValue,
            };
            return true;
        }

        // i32 -> f32
        if (prev.Type.SameAs(PrimitiveTypeKind.I32) &&
            targetType.SameAs(PrimitiveTypeKind.F32))
        {
            compiledStatement = new CompiledCast()
            {
                Value = prev,
                Type = targetType,
                TypeExpression = targetTypeExpression,
                Allocator = null,
                Location = typeCast.Location,
                SaveValue = typeCast.SaveValue,
            };
            return true;
        }

        // fixme
        compiledStatement = new CompiledCast()
        {
            Value = prev,
            Type = targetType,
            Allocator = null,
            Location = typeCast.Location,
            SaveValue = typeCast.SaveValue,
            TypeExpression = targetTypeExpression,
        };
        return true;
    }
    bool CompileExpression(Expression statement, [NotNullWhen(true)] out CompiledExpression? compiledStatement, GeneralType? expectedType = null)
    {
        Settings.CancellationToken.ThrowIfCancellationRequested();

        if (statement is IMissingNode)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Incomplete AST", statement, @break: false, isTellingNothing: true));
            compiledStatement = null;
            return false;
        }

        bool res = statement switch
        {
            ListExpression v => CompileExpression(v, out compiledStatement, expectedType),
            PackExpression v => CompileExpression(v, out compiledStatement, expectedType),
            BinaryOperatorCallExpression v => CompileExpression(v, out compiledStatement, expectedType),
            UnaryOperatorCallExpression v => CompileExpression(v, out compiledStatement),
            LiteralExpression v => CompileExpression(v, out compiledStatement, expectedType),
            IdentifierExpression v => CompileExpression(v, out compiledStatement, expectedType),
            TemplateIdentifierInstanceExpression v => CompileExpression(v, out compiledStatement, expectedType),
            GetReferenceExpression v => CompileExpression(v, out compiledStatement, expectedType),
            DereferenceExpression v => CompileExpression(v, out compiledStatement, expectedType),
            NewInstanceExpression v => CompileExpression(v, out compiledStatement, expectedType),
            ConstructorCallExpression v => CompileExpression(v, out compiledStatement, expectedType),
            IndexCallExpression v => CompileExpression(v, out compiledStatement, expectedType),
            FieldExpression v => CompileExpression(v, out compiledStatement, expectedType),
            ReinterpretExpression v => CompileExpression(v, out compiledStatement, expectedType),
            ManagedTypeCastExpression v => CompileExpression(v, out compiledStatement, expectedType),
            ArgumentExpression v => CompileExpression(v, out compiledStatement, expectedType),
            AnyCallExpression v => CompileExpression(v, out compiledStatement, expectedType),
            LambdaExpression v => CompileExpression(v, out compiledStatement, expectedType),
            _ => throw new UnreachableException(statement.GetType().Name),
        };

        if (compiledStatement is not CompiledConstantValue
            && (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics)
            && TryCompute(compiledStatement, out CompiledValue evaluated, out _)
            && evaluated.TryCast(compiledStatement.Type, out CompiledValue casted))
        {
            Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Expression evaluated with result {casted}", compiledStatement));
            SetPredictedValue(statement, casted);
            if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
            {
                compiledStatement = CompiledConstantValue.Create(casted, compiledStatement);
            }
        }

        return res;
    }
    bool CompileExpression(TemplateArgumentExpressionValue expression, TemplateParameterDefinition? definition, [NotNullWhen(true)] out CompiledTemplateArgument? compiledExpression)
    {
        compiledExpression = null;
        expression.Reference = definition;

        if (!CompileExpression(expression.Value, out CompiledExpression? valueExpr))
        {
            return false;
        }

        if (!TryCompute(valueExpr, out CompiledValue value, out PossibleDiagnostic? error))
        {
            Diagnostics.Add(error.ToError(expression.Value));
            return false;
        }

        compiledExpression = new CompiledTemplateArgumentValue()
        {
            Value = value,
            Definition = definition,
        };
        return true;
    }
    bool CompileExpression(TemplateArgumentExpressionType expression, TemplateParameterDefinition? definition, [NotNullWhen(true)] out CompiledTemplateArgument? compiledExpression)
    {
        compiledExpression = null;
        expression.Reference = definition;

        if (!CompileType(expression.Value, out GeneralType? value, Diagnostics))
        {
            return false;
        }

        compiledExpression = new CompiledTemplateArgumentType()
        {
            Value = value,
            Definition = definition,
        };
        return true;
    }
    bool CompileExpression(TemplateArgumentExpression expression, TemplateParameterDefinition? definition, [NotNullWhen(true)] out CompiledTemplateArgument? compiledExpression)
    {
        return expression switch
        {
            TemplateArgumentExpressionType v => CompileExpression(v, definition, out compiledExpression),
            TemplateArgumentExpressionValue v => CompileExpression(v, definition, out compiledExpression),
            _ => throw new UnreachableException(expression.GetType().Name),
        };
    }
    bool CompileExpression(IReadOnlyList<TemplateArgumentExpression> expressions, IReadOnlyList<TemplateParameterDefinition>? definitions, [NotNullWhen(true)] out ImmutableArray<CompiledTemplateArgument> compiledExpression)
    {
        if (definitions is not null && expressions.Count != definitions.Count) throw new InternalExceptionWithoutContext();

        List<CompiledTemplateArgument> res = new();
        bool success = true;

        for (int i = 0; i < expressions.Count; i++)
        {
            if (!CompileExpression(expressions[i], definitions?[i], out CompiledTemplateArgument? v))
            {
                success = false;
            }
            else
            {
                res.Add(v);
            }
        }

        compiledExpression = res.ToImmutableArray();
        return success;
    }
    bool CompileExpression(IEnumerable<Expression> expressions, out ImmutableArray<CompiledExpression> compiledExpressions)
    {
        bool success = true;
        ImmutableArray<CompiledExpression>.Builder result = ImmutableArray.CreateBuilder<CompiledExpression>();
        foreach (Expression expression in expressions)
        {
            if (!CompileExpression(expression, out CompiledExpression? compiledExpression))
            {
                success = false;
            }
            else
            {
                result.Add(compiledExpression);
            }
        }
        compiledExpressions = result.ToImmutable();
        return success;
    }

    bool CompileExpression(IEnumerable<TypeInstance> expressions, out ImmutableArray<CompiledTypeExpression> compiledExpressions)
    {
        bool success = true;
        ImmutableArray<CompiledTypeExpression>.Builder result = ImmutableArray.CreateBuilder<CompiledTypeExpression>();
        foreach (TypeInstance expression in expressions)
        {
            if (!CompileStatement(expression, out CompiledTypeExpression? compiledExpression, Diagnostics))
            {
                success = false;
            }
            else
            {
                result.Add(compiledExpression);
            }
        }
        compiledExpressions = result.ToImmutable();
        return success;
    }

    bool CompileExpression(IEnumerable<TypeInstance> expressions, out ImmutableArray<GeneralType> compiledExpressions)
    {
        bool success = true;
        ImmutableArray<GeneralType>.Builder result = ImmutableArray.CreateBuilder<GeneralType>();
        foreach (TypeInstance expression in expressions)
        {
            if (!CompileStatement(expression, out CompiledTypeExpression? compiledExpression, Diagnostics))
            {
                success = false;
            }
            else if (!CompileType(compiledExpression, out GeneralType? type, out PossibleDiagnostic? error))
            {
                success = false;
                Diagnostics.Add(error.ToError(expression));
            }
            else
            {
                result.Add(type);
                SetStatementType(expression, compiledExpression);
                SetStatementType(expression, type);
            }
        }
        compiledExpressions = result.ToImmutable();
        return success;
    }

    static void ResolveReference(ref CompiledExpression expression, GeneralType? expectedType = null)
    {
        if (!expression.Type.Is(out ReferenceType? referenceType)) return;
        if (expectedType is not null && expectedType.Is<IReferenceType>()) return;
        expression = new CompiledDereference()
        {
            Address = expression,
            Type = referenceType.To,
            Location = expression.Location,
            SaveValue = expression.SaveValue,
        };
    }
}
