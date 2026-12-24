using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Tokens;

namespace Vibrissa.Compiler;

public partial class StatementCompiler
{
    bool CompileAllocation(CompiledTypeExpression type, [NotNullWhen(true)] out CompiledExpression? compiledStatement)
    {
        if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating) || Settings.OptimizationDiagnostics)
        {
            if (FindSize(type, out int typeSize, out PossibleDiagnostic? typeSizeError, Settings.RuntimeInfo))
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Allocation size computed as {typeSize}", type));
                if (Settings.Optimizations.HasFlag(OptimizationSettings.StatementEvaluating))
                {
                    return CompileAllocation(typeSize, type.Location, out compiledStatement);
                }
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.FailedOptimization($"Failed to compute allocation size", type).WithSuberrors(typeSizeError.ToError(type, false)));
            }
        }

        compiledStatement = null;

        ImmutableArray<CompiledExpression> argumentExpressions = ImmutableArray.Create<CompiledExpression>(new CompiledSizeof()
        {
            Of = type,
            Location = type.Location,
            SaveValue = true,
            Type = SizeofStatementType,
        });

        if (!TryGetBuiltinFunction(BuiltinFunctions.Allocate, argumentExpressions, type.Location.File, out FunctionQueryResult<CompiledFunctionDefinition>? result, out PossibleDiagnostic? error, AddCompilable))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function with attribute `[{AttributeConstants.BuiltinIdentifier}(\"{BuiltinFunctions.Allocate}\")]` not found", type)
                .WithSuberrors(error.ToError(type)));
            return false;
        }

        result.ReplaceArgumentsIfNeeded(ref argumentExpressions);

        if (!CompileArguments(default, argumentExpressions, result.Function, result.TemplateArguments, out ImmutableArray<CompiledArgument> compiledArguments))
        {
            return false;
        }

        result.Function.AddReference(type);

        CompiledFunctionDefinition allocator = result.Function;
        if (!allocator.ReturnSomething)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function with attribute `[{AttributeConstants.BuiltinIdentifier}(\"{BuiltinFunctions.Allocate}\")]` should return something", allocator.Definition.Type));
            return false;
        }

        if (!allocator.Definition.CanUse(type.Location.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{allocator.ToReadable()}` cannot be called due to its protection level", type));
            return false;
        }

        if (allocator.ExternalFunctionName is not null)
        {
            if (!ExternalFunctions.TryGet(allocator.ExternalFunctionName, out IExternalFunction? externalFunction, out PossibleDiagnostic? exception))
            {
                Diagnostics.Add(exception.ToError(allocator.Definition));
                return false;
            }

            return CompileFunctionCall_External(compiledArguments, true, allocator, externalFunction, type.Location, out compiledStatement);
        }

        compiledStatement = new CompiledFunctionCall()
        {
            Function = new(allocator, result.TemplateArguments),
            Arguments = compiledArguments,
            Location = type.Location,
            SaveValue = true,
            Type = allocator.Type,
        };
        return true;
    }
    bool CompileAllocation(int size, Location sizeLocation, [NotNullWhen(true)] out CompiledExpression? compiledStatement)
    {
        compiledStatement = null;

        if (!GetLiteralType(LiteralType.Integer, out GeneralType? intType, out PossibleDiagnostic? typeError))
        {
            intType = SizeofStatementType;
            Diagnostics.Add(DiagnosticAt.Warning($"No type defined for integer literals, using the default `{intType}`", sizeLocation, ignoreOnPartialSource: true).WithSuberrors(typeError.ToError(sizeLocation, false)));
        }

        ImmutableArray<CompiledExpression> argumentExpressions = ImmutableArray.Create<CompiledExpression>(new CompiledConstantValue()
        {
            Value = CompiledValue.CreateUnsafe(size, intType),
            Location = sizeLocation,
            SaveValue = true,
            Type = intType,
        });

        if (!TryGetBuiltinFunction(BuiltinFunctions.Allocate, argumentExpressions, sizeLocation.File, out FunctionQueryResult<CompiledFunctionDefinition>? result, out PossibleDiagnostic? error, AddCompilable))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function with attribute `[{AttributeConstants.BuiltinIdentifier}(\"{BuiltinFunctions.Allocate}\")]` not found: {error}", sizeLocation));
            return false;
        }

        result.ReplaceArgumentsIfNeeded(ref argumentExpressions);

        result.Function.AddReference(sizeLocation);

        if (!CompileArguments(default, argumentExpressions, result.Function, result.TemplateArguments, out ImmutableArray<CompiledArgument> compiledArguments))
        {
            return false;
        }

        CompiledFunctionDefinition allocator = result.Function;
        if (!allocator.ReturnSomething)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function with attribute `[{AttributeConstants.BuiltinIdentifier}(\"{BuiltinFunctions.Allocate}\")]` should return something", allocator.Definition.Type));
            return false;
        }

        if (!allocator.Definition.CanUse(sizeLocation.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{allocator.ToReadable()}` cannot be called due to its protection level", sizeLocation));
            return false;
        }

        if (allocator.ExternalFunctionName is not null)
        {
            if (!ExternalFunctions.TryGet(allocator.ExternalFunctionName, out IExternalFunction? externalFunction, out PossibleDiagnostic? exception))
            {
                Diagnostics.Add(exception.ToError(allocator.Definition));
                return false;
            }

            return CompileFunctionCall_External(compiledArguments, true, allocator, externalFunction, sizeLocation, out compiledStatement);
        }

        compiledStatement = new CompiledFunctionCall()
        {
            Function = new(allocator, result.TemplateArguments),
            Arguments = compiledArguments,
            Location = sizeLocation,
            SaveValue = true,
            Type = allocator.Type,
        };
        return true;
    }
    bool CompileDeallocation(GeneralType deallocateableType, Location location, [NotNullWhen(true)] out CompiledFunctionDefinition? deallocator)
    {
        deallocator = null;
        ImmutableArray<CompiledExpression> argumentExpressions = ImmutableArray.Create<CompiledExpression>(
            new CompiledMeowExpression()
            {
                Location = location,
                SaveValue = true,
                Type = deallocateableType,
            }
        );

        if (!TryGetBuiltinFunction(BuiltinFunctions.Free, argumentExpressions, location.File, out FunctionQueryResult<CompiledFunctionDefinition>? result, out PossibleDiagnostic? notFoundError, AddCompilable))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function with attribute `[{AttributeConstants.BuiltinIdentifier}(\"{BuiltinFunctions.Free}\")]` not found", location).WithSuberrors(notFoundError.ToError(location)));
            return false;
        }

        result.Function.AddReference(new CompiledMeowExpression() { Location = location, SaveValue = true, Type = deallocateableType });

        result.ReplaceArgumentsIfNeeded(ref argumentExpressions);

        deallocator = result.Function;

        if (!deallocator.Definition.CanUse(location.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{deallocator.ToReadable()}` cannot be called due to its protection level", location));
            return false;
        }

        if (deallocator.ExternalFunctionName is not null)
        {
            throw new NotImplementedException();
        }

        return true;
    }

    public bool CompileStatement(ImmutableArray<TypeInstance> types, [NotNullWhen(true)] out ImmutableArray<CompiledTypeExpression> result, DiagnosticsCollection diagnostics)
    {
        result = default;

        ImmutableArray<CompiledTypeExpression>.Builder _result = ImmutableArray.CreateBuilder<CompiledTypeExpression>(types.Length);
        foreach (TypeInstance item in types)
        {
            if (!CompileStatement(item, out CompiledTypeExpression? _item, diagnostics)) return false;
            _result.Add(_item);
        }
        result = _result.MoveToImmutable();
        return true;
    }

    bool CompileCleanup(GeneralType deallocateableType, Location location, [NotNullWhen(true)] out CompiledCleanup? compiledCleanup)
    {
        compiledCleanup = null;

        ImmutableArray<GeneralType> arguments = ImmutableArray.Create<GeneralType>(deallocateableType);

        FunctionQueryResult<CompiledGeneralFunctionDefinition>? deinitializer = null;
        CompiledFunctionDefinition? deallocator;

        if (AllowDeallocate(deallocateableType))
        {
            if (!CompileDeallocation(deallocateableType, location, out deallocator))
            {
                return false;
            }
        }
        else
        {
            deallocator = null;
        }

        PossibleDiagnostic? deinitializerError = null;

        if (deallocateableType.Is(out PointerType? deallocateablePointerType))
        {
            if (!GetGeneralFunction(deallocateablePointerType.To, arguments, BuiltinFunctionIdentifiers.Deinitializer, location.File, out deinitializer, out deinitializerError, AddCompilable))
            {
                //if (deallocateablePointerType.To.Is<StructType>())
                //{
                //    Diagnostics.Add(DiagnosticAt.Warning($"Destructor for type `{deallocateablePointerType.To}` not found", location).WithSuberrors(error.ToWarning(location)));
                //}
                deinitializer = null;
            }
            else
            {
                deinitializer.Function.AddReference(null, location);
            }
        }
        else
        {
            if (!GetGeneralFunction(deallocateableType, arguments, BuiltinFunctionIdentifiers.Deinitializer, location.File, out deinitializer, out deinitializerError, AddCompilable))
            {
                //if (deallocateableType.Is<StructType>())
                //{
                //    Diagnostics.Add(DiagnosticAt.Warning($"Destructor for type `{deallocateableType}` not found", location).WithSuberrors(error.ToWarning(location)));
                //}
                deinitializer = null;
            }
            else
            {
                deinitializer.Function.AddReference(null, location);
            }
        }

        if (deinitializer is not null
            && !deinitializer.Function.Definition.CanUse(location.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Destructor for type `{deallocateableType}` cannot be called due to its protection level", location));
            return false;
        }

        if (deallocator is null && deinitializer is null)
        {
            //Diagnostics.Add(DiagnosticAt.Error($"Deinitializer for type `{deallocateableType}` not found", location).WithSuberrors(deinitializerError?.ToError(location)));
        }

        compiledCleanup = new CompiledCleanup()
        {
            Deallocator = TemplateInstance.New(deallocator, null),
            Deinitializer = TemplateInstance.New(deinitializer),
            Location = location,
            TrashType = deallocateableType,
        };
        return true;
    }

    bool CompileCleanup(CompiledExpression value, [NotNullWhen(true)] out CompiledCleanup? compiledCleanup, out CompiledExpression assignedValue)
    {
        compiledCleanup = null;
        assignedValue = value;

        ImmutableArray<CompiledExpression> arguments = ImmutableArray.Create<CompiledExpression>(value);

        FunctionQueryResult<CompiledGeneralFunctionDefinition>? deinitializer = null;
        CompiledFunctionDefinition? deallocator;

        if (AllowDeallocate(value.Type))
        {
            if (!CompileDeallocation(value.Type, value.Location, out deallocator))
            {
                return false;
            }
        }
        else
        {
            deallocator = null;
        }

        PossibleDiagnostic? deinitializerError = null;

        if (value.Type.Is(out PointerType? deallocateablePointerType))
        {
            if (!GetGeneralFunction(deallocateablePointerType.To, arguments, BuiltinFunctionIdentifiers.Deinitializer, value.Location.File, out deinitializer, out deinitializerError, AddCompilable))
            {
                //if (deallocateablePointerType.To.Is<StructType>())
                //{
                //    Diagnostics.Add(DiagnosticAt.Warning($"Destructor for type `{deallocateablePointerType.To}` not found", location).WithSuberrors(error.ToWarning(location)));
                //}
                deinitializer = null;
            }
            else
            {
                deinitializer.Function.AddReference(null, value.Location);
            }
        }
        else
        {
            if (!GetGeneralFunction(value.Type, arguments, BuiltinFunctionIdentifiers.Deinitializer, value.Location.File, out deinitializer, out deinitializerError, AddCompilable))
            {
                //if (deallocateableType.Is<StructType>())
                //{
                //    Diagnostics.Add(DiagnosticAt.Warning($"Destructor for type `{deallocateableType}` not found", value).WithSuberrors(error.ToWarning(value)));
                //}
                deinitializer = null;
            }
            else
            {
                deinitializer.Function.AddReference(null, value.Location);
            }
        }

        if (deinitializer is not null)
        {
            deinitializer.ReplaceArgumentsIfNeeded(ref arguments);
            assignedValue = arguments[0];
        }

        if (deinitializer is not null
            && !deinitializer.Function.Definition.CanUse(value.Location.File))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Destructor for type `{value.Type}` cannot be called due to its protection level", value));
        }

        if (deallocator is null && deinitializer is null)
        {
            //Diagnostics.Add(DiagnosticAt.Error($"Deinitializer for type `{value.Type}` not found", value).WithSuberrors(deinitializerError?.ToError(value)));
        }

        compiledCleanup = new CompiledCleanup()
        {
            Deallocator = TemplateInstance.New(deallocator, null),
            Deinitializer = TemplateInstance.New(deinitializer),
            Location = value.Location,
            TrashType = value.Type,
        };
        return true;
    }

    bool CompileStatement(TypeInstance typeInstance, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics) => typeInstance switch
    {
        TypeInstanceSimple v => CompileStatement(v, out result, diagnostics),
        TypeInstanceFunction v => CompileStatement(v, out result, diagnostics),
        TypeInstanceStackArray v => CompileStatement(v, out result, diagnostics),
        TypeInstancePointer v => CompileStatement(v, out result, diagnostics),
        TypeInstanceReference v => CompileStatement(v, out result, diagnostics),
        MissingTypeInstance v => CompileStatement(v, out result, diagnostics),
        _ => throw new UnreachableException(),
    };
    bool CompileStatement(MissingTypeInstance type, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics)
    {
        result = null;
        diagnostics.Add(DiagnosticAt.Error("Incomplete AST", type, @break: false, isTellingNothing: true));
        return false;
    }
    bool CompileStatement(TypeInstanceSimple type, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics)
    {
        result = null;

        if (type.TemplateArguments is null && TypeKeywords.PrimitiveTypes.TryGetValue(type.Identifier.Content, out PrimitiveTypeKind primitiveType))
        {
            result = new CompiledPrimitiveTypeExpression(primitiveType, type.Location);
            type.Identifier.AnalyzedType = TokenAnalyzedType.BuiltinType;
            SetStatementType(type, result);
            return true;
        }

        if (type.TemplateArguments is null && type.Identifier.Content == TypeKeywords.Any)
        {
            result = new CompiledAnyTypeExpression(type.Location);
            type.Identifier.AnalyzedType = TokenAnalyzedType.BuiltinType;
            SetStatementType(type, result);
            return true;
        }

        if (type.TemplateArguments is null && type.Identifier.Content == TypeKeywords.Void)
        {
            result = new CompiledVoidTypeExpression(type.Location);
            type.Identifier.AnalyzedType = TokenAnalyzedType.BuiltinType;
            SetStatementType(type, result);
            return true;
        }

        {
            PossibleDiagnostic? aliasError = null;
            PossibleDiagnostic? enumError = null;
            PossibleDiagnostic? templateTypeError = null;

            if (type.TemplateArguments is null)
            {
                if (Frames.Count > 0 && Frames.Last.TemplateArguments.TryGetValue(type.Identifier.Content, out CompiledTemplateArgument? templateArgument))
                {
                    SetStatementReference(type, templateArgument);

                    if (templateArgument is CompiledTemplateArgumentType templateArgumentType)
                    {
                        type.Identifier.AnalyzedType = TokenAnalyzedType.TemplateParameter;
                        result = CompiledTypeExpression.CreateAnonymous(templateArgumentType.Value, type.Location);

                        SetStatementType(type, result);
                        templateArgumentType.AddReference(type);
                        goto ok;
                    }
                    else
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Template parameter `{templateArgument.Definition}` is not a type", type));
                        return false;
                    }
                }

                if (Frames.Count > 0 && Frames.Last.TemplateParameters.TryGetValue(v => v.Identifier.Content == type.Identifier.Content, out TemplateParameterDefinition? templateParameter))
                {
                    type.Identifier.AnalyzedType = TokenAnalyzedType.TemplateParameter;
                    result = new CompiledUnresolvedTemplateTypeExpression(templateParameter, type.File, type.Location);
                    SetStatementReference(type, templateParameter);
                    SetStatementType(type, result);
                    goto ok;
                }

                if (GenericParameters.Count > 0 && GenericParameters.Last.TryGetValue(v => v.Identifier.Content == type.Identifier.Content, out templateParameter))
                {
                    type.Identifier.AnalyzedType = TokenAnalyzedType.TemplateParameter;
                    result = new CompiledUnresolvedTemplateTypeExpression(templateParameter, type.File, type.Location);
                    SetStatementReference(type, templateParameter);
                    SetStatementType(type, result);
                    goto ok;
                }

                templateTypeError = new PossibleDiagnostic($"Template parameter `{type.Identifier.Content}` not found", isTellingNothing: true);

                if (GetAlias(type.Identifier.Content, type.File, out AliasDefinition? aliasDefinition, out aliasError))
                {
                    CompiledAlias compiled = CompileAlias(aliasDefinition);

                    type.Identifier.AnalyzedType = compiled.Value.FinalValue switch
                    {
                        CompiledAnyTypeExpression => TokenAnalyzedType.BuiltinType,
                        CompiledVoidTypeExpression => TokenAnalyzedType.BuiltinType,
                        CompiledPrimitiveTypeExpression => TokenAnalyzedType.BuiltinType,
                        CompiledStructTypeExpression => TokenAnalyzedType.Struct,
                        CompiledUnresolvedTemplateTypeExpression => TokenAnalyzedType.TemplateParameter,
                        CompiledEnumTypeExpression => TokenAnalyzedType.Enum,
                        _ => TokenAnalyzedType.Type,
                    };
                    compiled.AddReference(type);
                    SetStatementReference(type, aliasDefinition);

                    result = new CompiledAliasTypeExpression(compiled, type.Location);
                    SetStatementType(type, result);
                    goto ok;
                }

                if (GetEnum(type.Identifier.Content, type.File, out EnumDefinition? enumDefinition, out enumError))
                {
                    CompiledEnum compiled = CompileEnum(enumDefinition);

                    type.Identifier.AnalyzedType = TokenAnalyzedType.Enum;
                    compiled.AddReference(new IdentifierExpression(type.Identifier, type.File));
                    SetStatementReference(type, enumDefinition);

                    result = new CompiledEnumTypeExpression(compiled, type.Location);
                    SetStatementType(type, result);
                    goto ok;
                }
            }

            if (GetStruct(type.Identifier.Content, type.TemplateArguments?.Arguments.Length, type.File, out StructDefinition? structDefinition, out PossibleDiagnostic? structError))
            {
                CompiledStruct compiled = CompileStruct(structDefinition);

                type.Identifier.AnalyzedType = TokenAnalyzedType.Struct;
                compiled.AddReference(type);
                SetStatementReference(type, structDefinition);

                result = new CompiledStructTypeExpression(compiled, type.File, type.Location);
                SetStatementType(type, result);
                goto ok;
            }

            result = null;
            diagnostics.Add(DiagnosticAt.Error($"Can't find type `{type}`", type, ignoreOnPartialSource: true).WithSuberrors(ImmutableArray.Create(
                aliasError?.ToError(type),
                structError?.ToError(type),
                enumError?.ToError(type),
                templateTypeError?.ToError(type)
            )));
            return false;

        ok:;
        }

        if (result.Is(out CompiledStructTypeExpression? resultStructType) &&
            resultStructType.Struct.Definition.Template is not null)
        {
            if (type.TemplateArguments is not null)
            {
                if (!CompileExpression(type.TemplateArguments.Arguments, resultStructType.Struct.Definition.Template.Parameters, out ImmutableArray<CompiledTemplateArgument> templateArguments)) return false;
                result = new CompiledStructTypeExpression(resultStructType.Struct, type.File, templateArguments, type.Location);
            }
            else
            {
                result = new CompiledStructTypeExpression(resultStructType.Struct, type.File, type.Location);
            }
        }

        SetStatementType(type, result);
        return true;
    }
    bool CompileStatement(TypeInstanceFunction type, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics)
    {
        result = null;

        if (!CompileStatement(type.FunctionReturnType, out CompiledTypeExpression? returnType, diagnostics)) return false;
        if (!CompileStatement(type.FunctionParameterTypes, out ImmutableArray<CompiledTypeExpression> parameters, diagnostics)) return false;

        result = new CompiledFunctionTypeExpression(returnType, parameters, type.ClosureModifier is not null, type.Location);
        SetStatementType(type, result);
        //type.SetAnalyzedType(result);
        return true;
    }
    bool CompileStatement(TypeInstanceStackArray type, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics)
    {
        result = null;

        if (!CompileStatement(type.StackArrayOf, out CompiledTypeExpression? of, diagnostics)) return false;

        if (type.StackArraySize is not null)
        {
            CompiledExpression? compiledLength;
            using (Diagnostics.MakeOverride(diagnostics))
            {
                if (!CompileExpression(type.StackArraySize, out compiledLength, Settings.ArrayLengthType))
                {
                    result = new CompiledArrayTypeExpression(of, null, type.Location);
                    SetStatementType(type, result);
                    return false;
                }
            }

            result = new CompiledArrayTypeExpression(of, compiledLength, type.Location);
            SetStatementType(type, result);
            //SetTypeType(type, result);
            return true;
        }
        else
        {
            result = new CompiledArrayTypeExpression(of, null, type.Location);
            SetStatementType(type, result);
            //SetTypeType(type, result);
            return true;
        }
    }
    bool CompileStatement(TypeInstancePointer type, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics)
    {
        result = null;

        if (!CompileStatement(type.To, out CompiledTypeExpression? to, diagnostics)) return false;

        result = new CompiledPointerTypeExpression(to, type.Location);
        SetStatementType(type, result);
        //type.SetAnalyzedType(result);

        return true;
    }
    bool CompileStatement(TypeInstanceReference type, [NotNullWhen(true)] out CompiledTypeExpression? result, DiagnosticsCollection diagnostics)
    {
        result = null;

        if (!CompileStatement(type.To, out CompiledTypeExpression? to, diagnostics)) return false;

        result = new CompiledReferenceTypeExpression(to, type.Location);
        SetStatementType(type, result);
        //type.SetAnalyzedType(result);

        return true;
    }

    bool CompileStatement(VariableDefinition newVariable, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;
        if (newVariable.Modifiers.Contains(ModifierKeywords.Const))
        {
            compiledStatement = new CompiledEmptyStatement()
            {
                Location = newVariable.Location,
            };
            return true;
        }

        if (LanguageConstants.KeywordList.Contains(newVariable.Identifier.Content))
        { Diagnostics.Add(DiagnosticAt.Error($"Illegal variable name `{newVariable.Identifier.Content}`", newVariable.Identifier, newVariable.File)); }

        GeneralType? type = null;
        if (newVariable.Type != StatementKeywords.Var)
        {
            if (!CompileType(newVariable.Type, out type, Diagnostics))
            {
                type ??= UnknownType.Instance;
            }
            else
            {
                if (type is ArrayType arrayType)
                {
                    if (newVariable.InitialValue is ListExpression literalList &&
                        arrayType.Length is null)
                    {
                        type = new ArrayType(arrayType.Of, new CompiledConstantValue()
                        {
                            Value = CompiledValue.CreateUnsafe(literalList.Values.Length, ArrayLengthType),
                            Type = ArrayLengthType,
                            Location = newVariable.Type.Location,
                            SaveValue = true,
                        });
                    }

                    if (newVariable.InitialValue is StringLiteralExpression literalStatement)
                    {
                        int realLength;

                        if (arrayType.Of.SameAs(PrimitiveTypeKind.U16))
                        {
                            realLength = literalStatement.Value.Length;
                        }
                        else if (arrayType.Of.SameAs(PrimitiveTypeKind.U8))
                        {
                            realLength = Encoding.UTF8.GetByteCount(literalStatement.Value);
                        }
                        else
                        {
                            goto skip;
                        }

                        CompiledConstantAccess definedLength = new CompiledConstantValue()
                        {
                            Value = CompiledValue.CreateUnsafe(realLength + 1, ArrayLengthType),
                            Type = ArrayLengthType,
                            Location = newVariable.Type.Location,
                            SaveValue = true,
                        };

                        if (arrayType.Length is not null)
                        {
                            definedLength = arrayType.Length;
                        }
                        else if (arrayType.Length is not null)
                        {
                            definedLength = arrayType.Length;
                        }

                        if (!definedLength.SameAs(CompiledValue.CreateUnsafe(realLength, ArrayLengthType)) &&
                            !definedLength.SameAs(CompiledValue.CreateUnsafe(realLength + 1, ArrayLengthType)))
                        {
                            Diagnostics.Add(DiagnosticAt.Error($"String literal's length ({realLength}) doesn't match with the type's length ({definedLength})", literalStatement));
                        }

                        type = new ArrayType(arrayType.Of, definedLength);

                    skip:;
                    }
                }

                if (!Frames.Last.IsTemplateInstance) newVariable.CompiledType = type;
            }
        }

        newVariable.Identifier.AnalyzedType = TokenAnalyzedType.VariableName;

        if (GetConstant(newVariable.Identifier.Content, newVariable.File, out _, out _))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Constant with name `{newVariable.Identifier}` already exists", newVariable.Identifier, newVariable.File));
            return false;
        }

        CompiledExpression? initialValue = null;

        CompileVariableAttributes(newVariable);

        if (newVariable.ExternalConstantName is not null)
        {
            ExternalConstant? externalConstant = ExternalConstants.FirstOrDefault(v => v.Name == newVariable.ExternalConstantName);
            if (externalConstant is null)
            {
                if (initialValue is null)
                {
                    Diagnostics.Add(DiagnosticAt.Warning($"External constant `{newVariable.ExternalConstantName}` not found", newVariable));
                }
            }
            else
            {
                if (type is null && !CompileType(externalConstant.Value.Type, out type, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(newVariable));
                    return false;
                }

                if (!externalConstant.Value.TryCast(type, out CompiledValue castedValue))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Can't cast external constant value {externalConstant.Value} of type `{externalConstant.Value.Type}` to {type}", newVariable));
                    return false;
                }

                initialValue = new CompiledConstantValue()
                {
                    Value = castedValue,
                    Location = newVariable.Location,
                    SaveValue = true,
                    Type = type,
                };
            }
        }

        if (newVariable.InternalConstantName is not null)
        {
            if (!InternalConstants.TryGetValue(newVariable.InternalConstantName, out GeneralType? internalConstantType))
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Internal constant `{newVariable.InternalConstantName}` not found", newVariable));
            }
            else
            {
                initialValue = new CompiledCompilerVariableAccess()
                {
                    Identifier = newVariable.InternalConstantName,
                    Location = newVariable.Location,
                    SaveValue = true,
                    Type = internalConstantType,
                };

                if (!IsAssignable(initialValue, type, out CompiledExpression? assigned, out PossibleDiagnostic? castError, out _))
                {
                    Diagnostics.Add(castError.ToError(newVariable.Type));
                    return false;
                }

                initialValue = assigned;
            }
        }

        bool success = true;

        if (initialValue is null && newVariable.InitialValue is not null)
        {
            if (!CompileExpression(newVariable.InitialValue, out initialValue, type))
            {
                success = false;
            }
            else
            {
                type = type is null
                    ? initialValue.Type
                    : GeneralType.TryInsertConstants(type, initialValue.Type);

                if (!IsAssignable(initialValue, type, out CompiledExpression? assignedInitialValue, out PossibleDiagnostic? castError, out _))
                {
                    Diagnostics.Add(castError.ToError(initialValue));
                    success = false;
                }
                else
                {
                    initialValue = assignedInitialValue;
                }
            }
        }

        if (success && initialValue is null && type is null)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Initial value for variable declaration with implicit type is required", newVariable));
        }

        if (type is null)
        {
            type = UnknownType.Instance;
        }

        SetStatementType(newVariable.Type, type);

        CompiledCleanup? compiledCleanup = null;
        if (newVariable.Modifiers.Contains(ModifierKeywords.Temp))
        {
            CompileCleanup(type, newVariable.Location, out compiledCleanup);
            if (!Frames.Last.IsTemplateInstance) newVariable.CleanupReference = compiledCleanup;
        }

        bool isGlobal = Frames.Last.IsTopLevel && Frames.Last.Scopes.Count <= 1;

        CompiledVariableDefinition compiledVariable = new()
        {
            Identifier = newVariable.Identifier.Content,
            TypeExpression = CompiledTypeExpression.CreateAnonymous(type, newVariable.Type.Location),
            Type = type,
            InitialValue = initialValue,
            Location = newVariable.Location,
            Cleanup = compiledCleanup ?? new CompiledCleanup()
            {
                Location = newVariable.Location,
                TrashType = type,
            },
            IsGlobal = isGlobal,
            Definition = newVariable,
        };

        SetStatementReference(newVariable, compiledVariable);

        if (isGlobal)
        { compiledStatement = CompiledGlobalVariables.Push(compiledVariable); }
        else
        { compiledStatement = Frames.Last.Scopes.Last.Variables.Push(compiledVariable); }

        return success;
    }
    bool CompileStatement(InstructionLabelDeclaration instructionLabel, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (!GetInstructionLabel(instructionLabel.Identifier.Content, out CompiledLabelDeclaration? compiledInstructionLabelDeclaration, out _))
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Instruction label `{instructionLabel.Identifier.Content}` not found. Possibly not compiled or some other internal errors (not your fault)", instructionLabel.Identifier, instructionLabel.File));
            return false;
        }

        compiledStatement = compiledInstructionLabelDeclaration;
        return true;
    }
    bool CompileStatement(KeywordCallStatement keywordCall, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (keywordCall.Keyword.Content == StatementKeywords.Return)
        {
            if (keywordCall.Arguments.Length > 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Return}`: required {0} or {1} passed {keywordCall.Arguments.Length}", keywordCall));
                return false;
            }

            CompiledExpression? returnValue = null;

            if (keywordCall.Arguments.Length == 1)
            {
                if (!CompileExpression(keywordCall.Arguments[0], out returnValue, Frames.Last.CurrentReturnType)) return false;
                Frames.Last.CurrentReturnType ??= returnValue.Type;

                if (Frames.Last.IsTopLevel && returnValue.Type.SameAs(Frames.Last.CurrentReturnType))
                {
                }
                else
                {
                    if (!IsAssignable(returnValue, Frames.Last.CurrentReturnType, out CompiledExpression? assignedReturnValue, out PossibleDiagnostic? castError, out _))
                    {
                        Diagnostics.Add(castError.ToError(keywordCall.Arguments[0]));
                    }

                    returnValue = assignedReturnValue;
                }
            }

            compiledStatement = new CompiledReturn()
            {
                Value = returnValue,
                Location = keywordCall.Location,
            };
            return true;
        }

        if (keywordCall.Keyword.Content == StatementKeywords.Crash)
        {
            if (keywordCall.Arguments.Length != 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Crash}`: required {1} passed {keywordCall.Arguments}", keywordCall));
                return false;
            }

            if (!CompileExpression(keywordCall.Arguments[0], out CompiledExpression? throwValue, new ArrayType(PrimitiveType.Char, null))) return false;

            ResolveReference(ref throwValue);

            compiledStatement = new CompiledCrash()
            {
                Value = throwValue,
                Location = keywordCall.Location,
            };
            return true;
        }

        if (keywordCall.Keyword.Content == StatementKeywords.Break)
        {
            if (keywordCall.Arguments.Length != 0)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Break}`: required {0} passed {keywordCall.Arguments.Length}", keywordCall));
                return false;
            }

            compiledStatement = new CompiledBreak()
            {
                Location = keywordCall.Location,
            };
            return true;
        }

        if (keywordCall.Keyword.Content == StatementKeywords.Continue)
        {
            if (keywordCall.Arguments.Length != 0)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Continue}`: required {0} passed {keywordCall.Arguments.Length}", keywordCall));
                return false;
            }

            compiledStatement = new CompiledContinue()
            {
                Location = keywordCall.Location,
            };
            return true;
        }

        if (keywordCall.Keyword.Content == StatementKeywords.Delete)
        {
            if (keywordCall.Arguments.Length != 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Delete}`: required {1} passed {keywordCall.Arguments.Length}", keywordCall));
                return false;
            }

            if (!CompileExpression(keywordCall.Arguments[0], out CompiledExpression? value)) return false;

            if (!CompileCleanup(value, out CompiledCleanup? compiledCleanup, out CompiledExpression? assignedValue)) return false;

            SetStatementReference(keywordCall, compiledCleanup);

            compiledStatement = new CompiledDelete()
            {
                Value = assignedValue,
                Cleanup = compiledCleanup,
                Location = keywordCall.Location,
            };
            return true;
        }

        if (keywordCall.Keyword.Content == StatementKeywords.Goto)
        {
            if (keywordCall.Arguments.Length != 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to `{StatementKeywords.Goto}`: required {1} passed {keywordCall.Arguments.Length}", keywordCall));
                return false;
            }

            if (!CompileExpression(keywordCall.Arguments[0], out CompiledExpression? to)) return false;

            if (!IsAssignable(to, CompiledLabelDeclaration.Type, out CompiledExpression? assignedValue, out PossibleDiagnostic? castError, out _))
            {
                Diagnostics.Add(castError.ToError(keywordCall.Arguments[0]));
                return false;
            }

            to = assignedValue;

            compiledStatement = new CompiledGoto()
            {
                Value = to,
                Location = keywordCall.Location,
            };
            return true;
        }

        Diagnostics.Add(DiagnosticAt.Error($"Unknown keyword `{keywordCall.Keyword}`", keywordCall.Keyword, keywordCall.File));
        return false;
    }
    bool CompileStatement(SimpleAssignmentStatement setter, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        return CompileSetter(setter.Target, setter.Value, out compiledStatement);
    }
    bool CompileStatement(WhileLoopStatement whileLoop, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        Block block = Block.CreateIfNotBlock(whileLoop.Body);

        /*
        if (AllowEvaluating &&
            TryCompute(whileLoop.Condition, out CompiledValue condition))
        {
            if (condition)
            {
                Diagnostics.Add(Diagnostic.OptimizationNotice($"While loop condition evaluated as true", whileLoop.Condition));

                OnScopeEnter(block, false);

                CompileStatement(block, true);

                OnScopeExit(whileLoop.Block.Position.After(), whileLoop.Block.File);
            }
            else
            {
                Diagnostics.Add(Diagnostic.OptimizationNotice($"While loop fully trimmed", whileLoop));
            }
            return;
        }
        */

        CompiledExpression? condition;
        CompiledStatement? body;

        using (Frames.Last.Scopes.PushAuto(CompileScope(block.Statements)))
        {
            if (!CompileExpression(whileLoop.Condition, out condition)) return false;
            if (!CompileStatement(block, out body, true)) return false;
        }

        compiledStatement = new CompiledWhileLoop()
        {
            Condition = condition,
            Body = body,
            Location = whileLoop.Location,
        };
        return true;
    }
    bool CompileStatement(ForLoopStatement forLoop, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        CompiledStatement? initialization = null;
        CompiledExpression? condition = null;
        CompiledStatement? body;
        CompiledStatement? step = null;

        using (Frames.Last.Scopes.PushAuto(CompileScope(forLoop.Initialization is null ? Enumerable.Empty<Statement>() : Enumerable.Repeat(forLoop.Initialization, 1))))
        {
            if (forLoop.Initialization is not null && !CompileStatement(forLoop.Initialization, out initialization)) return false;
            if (forLoop.Condition is not null && !CompileExpression(forLoop.Condition, out condition)) return false;
            if (!CompileStatement(forLoop.Body, out body)) return false;
            if (forLoop.Step is not null && !CompileStatement(forLoop.Step, out step)) return false;
        }

        compiledStatement = new CompiledForLoop()
        {
            Initialization = initialization,
            Condition = condition,
            Step = step,
            Body = body,
            Location = forLoop.Location,
        };
        return true;
    }
    bool CompileStatement(IfBranchStatement @if, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (!CompileExpression(@if.Condition, out CompiledExpression? condition))
        {
            if (@if.Else is not null) CompileStatement(@if.Else, out _);
            CompileStatement(@if.Body, out _);
            return false;
        }

        if (condition is CompiledConstantValue evaluatedCondition && (Settings.Optimizations.HasFlag(OptimizationSettings.TrimUnreachable) || Settings.OptimizationDiagnostics))
        {
            if (evaluatedCondition.Value)
            {
                if (!StatementWalker.EnumerateNodes(@if.Else, StatementWalkerFilter.FrameOnlyFilter).OfType<InstructionLabelDeclaration>().Any())
                {
                    Diagnostics.Add(DiagnosticAt.OptimizationNotice($"If condition trimmed away", @if.Condition));
                    if (Settings.Optimizations.HasFlag(OptimizationSettings.TrimUnreachable))
                    {
                        return CompileStatement(@if.Body, out compiledStatement);
                    }
                }
            }
            else
            {
                if (!StatementWalker.EnumerateNodes(@if, StatementWalkerFilter.FrameOnlyFilter).OfType<InstructionLabelDeclaration>().Any())
                {
                    Diagnostics.Add(DiagnosticAt.OptimizationNotice($"If branch trimmed away", @if));
                    if (@if.Else is not null)
                    {
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.TrimUnreachable))
                        {
                            if (!CompileStatement(@if.Else, out compiledStatement)) return false;
                            if (compiledStatement is CompiledElse nextElse)
                            {
                                compiledStatement = nextElse.Body;
                            }
                            return true;
                        }
                    }
                    else
                    {
                        if (Settings.Optimizations.HasFlag(OptimizationSettings.TrimUnreachable))
                        {
                            compiledStatement = new CompiledEmptyStatement()
                            {
                                Location = @if.Location,
                            };
                            return true;
                        }
                    }
                }
            }
        }

        if (!CompileStatement(@if.Body, out CompiledStatement? body)) return false;

        CompiledBranch? next = null;
        if (@if.Else is not null)
        {
            BranchStatementBase nextLink = @if.Else;

            if (nextLink.Body is IfBranchStatement nextIfContainer1)
            {
                nextLink = nextIfContainer1;
            }
            else if (nextLink.Body is Block nextBlock
                    && nextBlock.Statements.Length == 1
                    && nextBlock.Statements[0] is IfBranchStatement nextIfContainer2)
            {
                nextLink = nextIfContainer2;
            }

            if (!CompileStatement(nextLink, out CompiledStatement? _next)) return false;

            next = _next is CompiledBranch v ? v : new CompiledElse()
            {
                Body = _next,
                Location = _next.Location,
            };
        }

        compiledStatement = new CompiledIf()
        {
            Condition = condition,
            Body = body,
            Next = next,
            Location = @if.Location,
        };
        return true;
    }
    bool CompileStatement(ElseBranchStatement @if, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (!CompileStatement(@if.Body, out CompiledStatement? body)) return false;

        compiledStatement = new CompiledElse()
        {
            Body = body,
            Location = @if.Location,
        };
        return true;
    }
    bool CompileStatement(BranchStatementBase branch, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        return branch switch
        {
            IfBranchStatement v => CompileStatement(v, out compiledStatement),
            ElseBranchStatement v => CompileStatement(v, out compiledStatement),
            _ => throw new UnreachableException(branch.GetType().Name),
        };
    }
    bool CompileStatement(Block block, [NotNullWhen(true)] out CompiledStatement? compiledStatement, bool ignoreScope = false)
    {
        if (CompileStatement(block, out CompiledBlock? compiledBlock, ignoreScope))
        {
            compiledStatement = compiledBlock;
            return true;
        }
        else
        {
            compiledStatement = null;
            return false;
        }
    }
    bool CompileStatement(Block block, [NotNullWhen(true)] out CompiledBlock? compiledStatement, bool ignoreScope = false)
    {
        compiledStatement = null;

        ImmutableArray<CompiledStatement>.Builder res = ImmutableArray.CreateBuilder<CompiledStatement>(block.Statements.Length);

        if (ignoreScope)
        {
            bool success = true;
            foreach (Statement statement in block.Statements)
            {
                if (!CompileStatement(statement, out CompiledStatement? item))
                {
                    success = false;
                    continue;
                }
                res.AddRange(ReduceStatements(item, Diagnostics));
            }
            if (!success) return false;

            compiledStatement = new CompiledBlock()
            {
                Statements = res.ToImmutable(),
                Location = block.Location,
            };
            return true;
        }

        using (Frames.Last.Scopes.PushAuto(CompileScope(block.Statements)))
        {
            bool success = true;
            foreach (Statement statement in block.Statements)
            {
                if (!CompileStatement(statement, out CompiledStatement? item))
                {
                    success = false;
                    continue;
                }
                res.AddRange(ReduceStatements(item, Diagnostics));
            }
            if (!success) return false;
        }

        compiledStatement = new CompiledBlock()
        {
            Statements = res.ToImmutable(),
            Location = block.Location,
        };
        return true;
    }
    bool CompileStatement(EmptyStatement statement, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = new CompiledEmptyStatement()
        {
            Location = new Location(statement.Position, statement.File),
        };
        return true;
    }
    bool CompileStatement(Statement statement, [NotNullWhen(true)] out CompiledStatement? compiledStatement, GeneralType? expectedType = null, bool resolveReference = true)
    {
        Settings.CancellationToken.ThrowIfCancellationRequested();

        if (statement is IMissingNode)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Incomplete AST", statement, @break: false, isTellingNothing: true));
            compiledStatement = null;
            return false;
        }

        switch (statement)
        {
            case Expression v:
                bool res = CompileExpression(v, out CompiledExpression? compiledStatementWithValue);
                compiledStatement = compiledStatementWithValue;
                return res;
            case VariableDefinition v: return CompileStatement(v, out compiledStatement);
            case KeywordCallStatement v: return CompileStatement(v, out compiledStatement);
            case AssignmentStatement v: return CompileStatement(v.ToAssignment(), out compiledStatement);
            case WhileLoopStatement v: return CompileStatement(v, out compiledStatement);
            case ForLoopStatement v: return CompileStatement(v, out compiledStatement);
            case IfBranchStatement v: return CompileStatement(v, out compiledStatement);
            case Block v: return CompileStatement(v, out compiledStatement);
            case InstructionLabelDeclaration v: return CompileStatement(v, out compiledStatement);
            case EmptyStatement v: return CompileStatement(v, out compiledStatement);
            default: throw new UnreachableException(statement.GetType().Name);
        }
    }

    bool CompileSetter(Statement target, Expression value, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (target is IMissingNode)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Incomplete AST", target, @break: false, isTellingNothing: true));
            compiledStatement = null;
            CompileExpression(value, out _);
            return false;
        }

        switch (target)
        {
            case IdentifierExpression v: return CompileSetter(v, value, out compiledStatement);
            case FieldExpression v: return CompileSetter(v, value, out compiledStatement);
            case IndexCallExpression v: return CompileSetter(v, value, out compiledStatement);
            case DereferenceExpression v: return CompileSetter(v, value, out compiledStatement);
            default:
                Diagnostics.Add(DiagnosticAt.Error($"The left side of the assignment operator should be a variable, field or memory address. Passed `{target.GetType().Name}`", target));
                return false;
        }
    }
    bool CompileSetter(IdentifierExpression target, Expression value, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (RegisterKeywords.TryGetValue(target.Content, out (Register Register, PrimitiveType Type) registerKeyword))
        {
            if (!CompileExpression(value, out CompiledExpression? _value, registerKeyword.Type)) return false;

            if (!IsAssignable(_value, registerKeyword.Type, out _value, out PossibleDiagnostic? castError, out _))
            { Diagnostics.Add(castError.ToError(value)); }

            compiledStatement = new CompiledSetter()
            {
                Target = new CompiledRegisterAccess()
                {
                    Register = registerKeyword.Register,
                    Location = target.Location.Union(value.Location),
                    SaveValue = true,
                    Type = registerKeyword.Type,
                },
                Value = _value,
                Location = target.Location.Union(value.Location),
                IsCompoundAssignment =
                    _value is CompiledBinaryOperatorCall _v1 &&
                    _v1.Left is CompiledRegisterAccess _v2 &&
                    _v2.Register == registerKeyword.Register,
            };
            return true;
        }

        if (GetConstant(target.Content, target.File, out CompiledVariableConstant? constant, out _))
        {
            target.AnalyzedType = TokenAnalyzedType.ConstantName;
            SetStatementReference(target, constant);

            Diagnostics.Add(DiagnosticAt.Error($"Can not set constant value: it is readonly", target));
            return false;
        }

        if (Frames.Last.TemplateArguments.TryGetValue(target.Content, out CompiledTemplateArgument? templateArgument))
        {
            SetStatementReference(target, templateArgument);
            Diagnostics.Add(DiagnosticAt.Error($"Cannot set a template parameter", target));

            if (templateArgument is CompiledTemplateArgumentValue templateArgumentValue)
            {
                target.AnalyzedType = TokenAnalyzedType.ConstantName;
                SetStatementType(target, PrimitiveType.Create(templateArgumentValue.Value.Type));
                templateArgumentValue.AddReference(target);
            }

            return false;
        }

        if (GetParameter(target.Content, out CompiledParameter? parameter, out PossibleDiagnostic? parameterNotFoundError))
        {
            if (target.Content != StatementKeywords.This)
            { target.AnalyzedType = TokenAnalyzedType.ParameterName; }
            SetStatementType(target, parameter.Type);
            SetStatementReference(target, parameter);

            if (!CompileExpression(value, out CompiledExpression? _value, parameter.Type)) return false;

            //if (!IsAssignable(_value, parameter.Type, out CompiledExpression? assigned, out PossibleDiagnostic? assignError, out _))
            //{ Diagnostics.Add(assignError.ToError(value)); }
            //else
            //{ _value = assigned; }

            if (!IsAssignable(_value, parameter.Type, out _value, out PossibleDiagnostic? castError, out _))
            {
                Diagnostics.Add(castError.ToError(value));
            }

            if (parameter.Definition.Modifiers.Contains(ModifierKeywords.Temp))
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Please don't assign a temp parameter. Thanks", target));
            }

            compiledStatement = new CompiledSetter()
            {
                Target = new CompiledParameterAccess()
                {
                    Parameter = parameter,
                    Location = target.Location.Union(value.Location),
                    SaveValue = true,
                    Type = parameter.Type,
                },
                Value = _value,
                Location = target.Location.Union(value.Location),
                IsCompoundAssignment =
                    _value is CompiledBinaryOperatorCall _v1 &&
                    _v1.Left is CompiledParameterAccess _v2 &&
                    Utils.ReferenceEquals(_v2.Parameter, parameter),
            };
            return true;
        }

        if (GetVariable(target.Content, out CompiledVariableDefinition? variable, out PossibleDiagnostic? variableNotFoundError))
        {
            target.AnalyzedType = TokenAnalyzedType.VariableName;
            SetStatementType(target, variable.Type);
            SetStatementReference(target, variable);

            if (!CompileExpression(value, out CompiledExpression? _value, variable.Type)) return false;

            //if (!IsAssignable(_value, variable.Type, out CompiledExpression? assigned, out PossibleDiagnostic? assignError, out _))
            //{ Diagnostics.Add(assignError.ToError(value)); }
            //else
            //{ _value = assigned; }

            if (variable.IsGlobal)
            { Diagnostics.Add(DiagnosticAt.Internal($"Trying to set local variable `{variable.Identifier}` but it was compiled as a global variable.", target)); }

            if (variable.Definition.Modifiers.Contains(ModifierKeywords.Temp))
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Please don't assign a temp variable. Thanks", target));
            }

            compiledStatement = new CompiledSetter()
            {
                Target = new CompiledVariableAccess()
                {
                    Variable = variable,
                    Type = variable.Type,
                    Location = target.Location.Union(value.Location),
                    SaveValue = true,
                },
                Value = _value,
                Location = target.Location.Union(value.Location),
                IsCompoundAssignment =
                    _value is CompiledBinaryOperatorCall _v1 &&
                    _v1.Left is CompiledVariableAccess _v2 &&
                    Utils.ReferenceEquals(_v2.Variable, variable),
            };
            return true;
        }

        if (GetGlobalVariable(target.Content, target.File, out CompiledVariableDefinition? globalVariable, out PossibleDiagnostic? globalVariableNotFoundError))
        {
            target.AnalyzedType = TokenAnalyzedType.VariableName;
            SetStatementType(target, globalVariable.Type);
            SetStatementReference(target, globalVariable);
            Frames.Last.CapturesGlobalVariables = true;

            if (!CompileExpression(value, out CompiledExpression? _value, globalVariable.Type)) return false;

            //if (!IsAssignable(_value, globalVariable.Type, out CompiledExpression? assigned, out PossibleDiagnostic? assignError, out _))
            //{ Diagnostics.Add(assignError.ToError(value)); }
            //else
            //{ _value = assigned; }

            if (!globalVariable.IsGlobal)
            { Diagnostics.Add(DiagnosticAt.Internal($"Trying to set global variable `{globalVariable.Identifier}` but it was compiled as a local variable.", target)); }

            if (globalVariable.Definition.Modifiers.Contains(ModifierKeywords.Temp))
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Please don't assign a temp variable. Thanks", target));
            }

            CompiledVariableAccess v = new()
            {
                Variable = globalVariable,
                Type = globalVariable.Type,
                Location = target.Location,
                SaveValue = true,
            };
            Frames.Last.UsedGlobals.Add(v);
            compiledStatement = new CompiledSetter()
            {
                Target = v,
                Value = _value,
                Location = target.Location.Union(value.Location),
                IsCompoundAssignment =
                    _value is CompiledBinaryOperatorCall _v1 &&
                    _v1.Left is CompiledVariableAccess _v2 &&
                    Utils.ReferenceEquals(_v2.Variable, globalVariable),
            };
            return true;
        }

        Diagnostics.AddRange(DiagnosticAt.Error($"Symbol `{target.Content}` not found", target, ignoreOnPartialSource: true, isTellingNothing: true)
            .WithSuberrors(
                parameterNotFoundError.ToError(target),
                variableNotFoundError.ToError(target),
                globalVariableNotFoundError.ToError(target)
            )
            .ReduceNonTelling());
        return false;
    }
    bool CompileSetter(FieldExpression target, Expression value, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        target.Identifier.AnalyzedType = TokenAnalyzedType.FieldName;

        if (!CompileExpression(target.Object, out CompiledExpression? prev))
        {
            CompileExpression(value, out _);
            return false;
        }

        GeneralType prevType = prev.Type;

        if (prevType.Is<IReferenceType>())
        {
            while (prevType.Is(out IReferenceType? referenceType))
            {
                prevType = referenceType.To;
            }

            if (!prevType.Is(out StructType? structPointerType))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Could not get the field offsets of type `{prevType}`", target.Object));
                return false;
            }

            if (!structPointerType.GetField(target.Identifier.Content, out CompiledField? compiledField, out PossibleDiagnostic? error1))
            {
                Diagnostics.Add(error1.ToError(target.Identifier, target.File));
                return false;
            }

            GeneralType type = GeneralType.InsertTemplateParameters(compiledField.Type, structPointerType.TemplateArguments);
            if (!CompileExpression(value, out CompiledExpression? _value, type)) return false;

            if (!IsAssignable(_value, type, out _value, out PossibleDiagnostic? castError2, out _))
            {
                Diagnostics.Add(castError2.ToError(value));
            }

            SetStatementType(target, compiledField.Type);
            SetStatementReference(target, compiledField);

            compiledStatement = new CompiledSetter()
            {
                Target = new CompiledFieldAccess()
                {
                    Object = prev,
                    Field = compiledField,
                    Type = type,
                    Location = target.Location,
                    SaveValue = true,
                },
                Location = target.Location,
                Value = _value,
                IsCompoundAssignment = false,
            };
            return true;
        }

        if (prevType.Is(out StructType? structType))
        {
            if (!structType.GetField(target.Identifier.Content, out CompiledField? compiledField, out PossibleDiagnostic? error2))
            {
                Diagnostics.Add(error2.ToError(target.Identifier, target.File));
                return false;
            }

            GeneralType type = GeneralType.TryInsertTemplateParameters(compiledField.Type, structType.TemplateArguments);
            if (!CompileExpression(value, out CompiledExpression? _value, type)) return false;

            if (!IsAssignable(_value, type, out _value, out PossibleDiagnostic? castError2, out _))
            {
                Diagnostics.Add(castError2.ToError(value));
            }

            SetStatementType(target, compiledField.Type);
            SetStatementReference(target, compiledField);

            compiledStatement = new CompiledSetter()
            {
                Target = new CompiledFieldAccess()
                {
                    Field = compiledField,
                    Object = prev,
                    Type = type,
                    Location = target.Location,
                    SaveValue = true,
                },
                Location = target.Location,
                Value = _value,
                IsCompoundAssignment = false,
            };
            return true;
        }

        Diagnostics.Add(DiagnosticAt.Error($"Type `{prevType}` doesn't have any fields", target.Identifier, target.File, ignoreOnPartialSource: prev.Type.Equals(UnknownType.Instance)));
        return false;
    }
    bool CompileSetter(IndexCallExpression target, Expression value, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (!CompileExpression(target.Object, out CompiledExpression? _base)) return false;
        if (!CompileExpression(target.Index, out CompiledExpression? _index)) return false;

        if (!CompileExpression(value, out CompiledExpression? _value)) return false;

        if (GetIndexSetter(_base, _value, _index, target.File, out FunctionQueryResult<CompiledFunctionDefinition>? indexer, out PossibleDiagnostic? indexerNotFoundError0, AddCompilable))
        {
            indexer.Function.AddReference(target, target.Location);
            if (CompileFunctionCall(target, ImmutableArray.Create(_base, _index, _value), ImmutableArray.Create(ArgumentExpression.Wrap(target.Object), target.Index, ArgumentExpression.Wrap(value)), indexer, out CompiledExpression? compiledStatement2))
            {
                compiledStatement = compiledStatement2;
                return true;
            }
            else
            {
                return false;
            }
        }

        if (GetIndexGetter(_base, _index, target.File, out indexer, out PossibleDiagnostic? indexerNotFoundError1, AddCompilable))
        {
            indexer.Function.AddReference(target, target.Location);
            if (CompileFunctionCall(target, ImmutableArray.Create(_base, _index), ImmutableArray.Create(ArgumentExpression.Wrap(target.Object), target.Index), indexer, out CompiledExpression? compiledStatement2))
            {
                if (compiledStatement2.Type.Is(out IReferenceType? referenceReturnType))
                {
                    Debugger.Break();
                    if (IsAssignable(_value.Type, referenceReturnType.To, out PossibleDiagnostic? castError2, out _))
                    {
                        compiledStatement = new CompiledSetter()
                        {
                            Target = new CompiledDereference()
                            {
                                Address = compiledStatement2,
                                Type = referenceReturnType.To,
                                Location = target.Location,
                                SaveValue = true,
                            },
                            Value = _value,
                            Location = target.Location.Union(value.Location),
                            IsCompoundAssignment = false,
                        };
                        return true;
                    }
                    else
                    {
                        indexerNotFoundError1 = castError2;
                    }
                }
                else
                {
                    indexerNotFoundError1 = new PossibleDiagnostic($"Indexer get return type must be a reference type to be able to use as a setter");
                }
            }
            else
            {
                return false;
            }
        }

        GeneralType? itemType = null;

        if (_base.Type.Is(out ArrayType? arrayType))
        {
            SetStatementType(target, itemType = arrayType.Of);
        }
        else if (_base.Type.Is(out IReferenceType? refType) &&
            refType.To.Is(out arrayType))
        {
            itemType = arrayType.Of;
        }
        else
        {
            Diagnostics.Add(indexerNotFoundError0.ToError(target));
            Diagnostics.Add(indexerNotFoundError1.ToError(target));
            PossibleDiagnostic? indexerError = new($"Type `{_base.Type.FinalValue}` is not an array", _base);
            Diagnostics.Add(indexerNotFoundError1.ToError(target));
            return false;
        }

        if (!IsAssignable(_value, itemType, out _value, out PossibleDiagnostic? castError, out _))
        {
            Diagnostics.Add(castError.ToError(value));
        }

        compiledStatement = new CompiledSetter()
        {
            Target = new CompiledElementAccess()
            {
                Base = _base,
                Index = _index,
                Type = itemType,
                Location = target.Location,
                SaveValue = true,
            },
            Value = _value,
            Location = target.Location.Union(value.Location),
            IsCompoundAssignment = false,
        };
        return true;
    }
    bool CompileSetter(DereferenceExpression target, Expression value, [NotNullWhen(true)] out CompiledStatement? compiledStatement)
    {
        compiledStatement = null;

        if (!CompileExpression(target.Expression, out CompiledExpression? prev)) return false;

        GeneralType targetType;
        if (prev.Type.Is(out PointerType? pointerType))
        { targetType = SetStatementType(target, pointerType.To); }
        else
        { targetType = SetStatementType(target, UnknownType.Instance); }

        if (!CompileExpression(value, out CompiledExpression? _value, targetType)) return false;

        if (!IsAssignable(_value, targetType, out _value, out PossibleDiagnostic? castError, out _))
        {
            Diagnostics.Add(castError.ToError(value));
        }

        if (!prev.Type.Is<PointerType>())
        {
            Diagnostics.Add(DiagnosticAt.Error($"Type `{prev.Type}` isn't a pointer", target.Expression));
            return false;
        }

        compiledStatement = new CompiledSetter()
        {
            Target = new CompiledDereference()
            {
                Address = prev,
                Type = targetType,
                Location = target.Location,
                SaveValue = true,
            },
            Value = _value,
            Location = target.Location.Union(value.Location),
            IsCompoundAssignment = false,
        };
        return true;
    }

    Scope CompileScope(IEnumerable<Statement> statements)
    {
        ImmutableArray<CompiledVariableConstant>.Builder localConstants = ImmutableArray.CreateBuilder<CompiledVariableConstant>();

        foreach (Statement item in statements)
        {
            if (item is VariableDefinition variableDeclaration)
            {
                if (variableDeclaration.Modifiers.Contains(ModifierKeywords.Const))
                {
                    if (!CompileConstant(variableDeclaration, out CompiledVariableConstant? variable)) continue;
                    localConstants.Add(variable);
                }
            }
        }

        return new Scope(localConstants.ToImmutable());
    }

    public static bool CompileType(
        RuntimeType type,
        [NotNullWhen(true)] out GeneralType? result,
        [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        switch (type)
        {
            case RuntimeType.U8: result = PrimitiveType.U8; error = null; return true;
            case RuntimeType.I8: result = PrimitiveType.I8; error = null; return true;
            case RuntimeType.U16: result = PrimitiveType.Char; error = null; return true;
            case RuntimeType.I16: result = PrimitiveType.I16; error = null; return true;
            case RuntimeType.U32: result = PrimitiveType.U32; error = null; return true;
            case RuntimeType.I32: result = PrimitiveType.I32; error = null; return true;
            case RuntimeType.F32: result = PrimitiveType.F32; error = null; return true;
            case RuntimeType.Null: result = null; error = new($"Invalid type"); return false;
            default: throw new UnreachableException();
        }
    }

    readonly List<TemplateInstance<FunctionThingDefinition>> _generatedFunctions = new();

#if UNITY
    static readonly Unity.Profiling.ProfilerMarker _m2 = new("Vibrissa.Compiler.Function");
#endif
    bool CompileFunction<TFunction>(TFunction function, ImmutableDictionary<string, CompiledTemplateArgument>? templateArguments, [NotNullWhen(true)] out CompiledFrame? frame)
        where TFunction : ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        frame = null;

        foreach (TemplateInstance<FunctionThingDefinition> item in _generatedFunctions)
        {
            if (Utils.ReferenceEquals(item.Template, function.Definition) && TemplateArgumentsEquals(item.TemplateArguments, templateArguments))
            {
                if (GeneratedFunctions.Any(v => Utils.ReferenceEquals(v.Function, function) && TemplateArgumentsEquals(v.TemplateArguments, templateArguments)))
                {
                    // Something went wrong bruh
                }
                return false;
            }
        }
        _generatedFunctions.Add(new TemplateInstance<FunctionThingDefinition>(function.Definition, templateArguments));

#if UNITY
        using var _1 = _m2.Auto();
#endif

        if (LanguageConstants.KeywordList.Except(BuiltinFunctionIdentifiers.All).Contains(function.Definition.Identifier.Content))
        {
            Diagnostics.Add(DiagnosticAt.Error($"The identifier `{function.Definition.Identifier}` is reserved as a keyword. Do not use it as a function name", function.Definition.Identifier, function.File));
            goto end;
        }

        if (function is IExternalFunctionDefinition externalFunctionDefinition &&
            externalFunctionDefinition.ExternalFunctionName is not null &&
            (ExternalFunctions.Any(v => v.Name == externalFunctionDefinition.ExternalFunctionName) || function.Definition.Block is null))
        {
            // fixme: hmmm
            return false;
        }

        if (function.Definition.Block is null)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{function.ToReadable()}` does not have a body", function.Definition));
            goto end;
        }

        GeneralType returnType = GeneralType.TryInsertTemplateParameters(function.Type, templateArguments);
        ImmutableArray<CompiledParameter>.Builder compiledParameters = ImmutableArray.CreateBuilder<CompiledParameter>();

        for (int i = 0; i < function.Definition.Parameters.Length; i++)
        {
            compiledParameters.Add(function.Parameters[i]);
        }

        ImmutableArray<CompiledLabelDeclaration>.Builder localInstructionLabels = ImmutableArray.CreateBuilder<CompiledLabelDeclaration>();

        foreach (InstructionLabelDeclaration instructionLabel in StatementWalker.EnumerateNodes(function.Definition.Block, StatementWalkerFilter.FrameOnlyFilter).OfType<InstructionLabelDeclaration>())
        {
            localInstructionLabels.Add(new CompiledLabelDeclaration()
            {
                Definition = instructionLabel,
                Location = instructionLabel.Location,
            });
        }

        using (StackAuto<CompiledFrame> _frame = Frames.PushAuto(new CompiledFrame()
        {
            TemplateArguments = templateArguments ?? ImmutableDictionary<string, CompiledTemplateArgument>.Empty,
            IsTemplate = function.Definition.IsTemplate,
            TemplateParameters = function.Definition.Template?.Parameters ?? (function.Definition as IInContext<StructDefinition?>)?.Context?.Template?.Parameters ?? ImmutableArray<TemplateParameterDefinition>.Empty,
            CompiledParameters = compiledParameters.ToImmutable(),
            InstructionLabels = localInstructionLabels.ToImmutable(),
            Scopes = new(),
            CurrentReturnType = returnType,
            IsTopLevel = false,
            IsEnd = true,
        }))
        {
            CompiledBlock? body;
            using (_frame.Value.Scopes.PushAuto(new Scope(ImmutableArray<CompiledVariableConstant>.Empty)))
            {
                if (!CompileStatement(function.Definition.Block, out body)) return false;
            }

            ImmutableArray<CapturedLocal>.Builder closureBuilder = ImmutableArray.CreateBuilder<CapturedLocal>(_frame.Value.CapturedVariables.Count + _frame.Value.CapturedParameters.Count);
            foreach (CompiledParameter item in _frame.Value.CapturedParameters)
            {
                closureBuilder.Add(new()
                {
                    ByRef = false,
                    Parameter = item,
                    Variable = null,
                });
            }
            foreach (CompiledVariableDefinition item in _frame.Value.CapturedVariables)
            {
                closureBuilder.Add(new()
                {
                    ByRef = false,
                    Parameter = null,
                    Variable = item,
                });
            }
            ImmutableArray<CapturedLocal> closure = closureBuilder.MoveToImmutable();

            function.IsMsilCompatible = function.IsMsilCompatible && _frame.Value.IsMsilCompatible;

            GeneratedFunctions.Add(new CompiledFunction(function, body, closure, templateArguments, _frame.Value.UsedGlobals.ToImmutableArray()));

            if (!closure.IsEmpty)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Closures are not supported in this context", function)
                    .WithRelatedInfo(closure.Select(v =>
                        v.Parameter is not null ? new DiagnosticRelatedInformationAt($"Captured parameter `{v.Parameter.Identifier}`", v.Parameter.Location) :
                        v.Variable is not null ? new DiagnosticRelatedInformationAt($"Captured variable `{v.Variable.Identifier}`", v.Variable.Location) :
                        new DiagnosticRelatedInformation("meow"))));
            }

            frame = _frame.Value;
            return true;
        }

    end:
        return false;
    }

    bool CompileFunctions<TFunction>(IEnumerable<TFunction> functions)
        where TFunction : IHaveInstructionOffset, IReferenceable, ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        bool compiledAnything = false;
        foreach (TFunction function in functions)
        {
            if (function.Definition.IsTemplate) continue;
            if (!Settings.CompileEverything)
            {
                if (!function.GetReferences().Any() && (function is not IExposeable exposeable || exposeable.ExposedFunctionName is null) && !function.Definition.Attributes.TryGetAttribute(AttributeConstants.BuiltinIdentifier, out _))
                { continue; }
            }

            if (CompileFunction(function, null, out _))
            { compiledAnything = true; }
        }
        return compiledAnything;
    }
    bool CompileFunctionTemplates<T>(IReadOnlyList<TemplateInstance<T>> functions)
        where T : IHaveInstructionOffset, ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        bool compiledAnything = false;
        int i = 0;
        while (i < functions.Count)
        {
            TemplateInstance<T> function = functions[i];
            i++;

            if (CompileFunction(function.Template, function.TemplateArguments, out _))
            { compiledAnything = true; }
        }
        return compiledAnything;
    }

#if UNITY
    static readonly Unity.Profiling.ProfilerMarker _m1 = new("Vibrissa.Compiler.TopLevelStatements");
#endif
    bool CompileTopLevelStatements(ImmutableArray<Statement> statements, [NotNullWhen(true)] out ImmutableArray<CompiledStatement> compiledStatements)
    {
#if UNITY
        using var _1 = _m1.Auto();
#endif

        ImmutableArray<CompiledStatement>.Builder res = ImmutableArray.CreateBuilder<CompiledStatement>(statements.Length);

        bool success = true;
        foreach (Statement statement in statements)
        {
            if (!CompileStatement(statement, out CompiledStatement? compiledStatement))
            {
                success = false;
                continue;
            }

            if (Settings.IsExpression)
            {
                res.Add(compiledStatement);
            }
            else
            {
                res.AddRange(ReduceStatements(compiledStatement, Diagnostics));
            }
        }
        if (!success)
        {
            compiledStatements = ImmutableArray<CompiledStatement>.Empty;
            return false;
        }

        compiledStatements = res.ToImmutable();
        return true;
    }

#if UNITY
    static readonly Unity.Profiling.ProfilerMarker _m4 = new("Vibrissa.Compiler.CompileExpression");
#endif
    bool CompileExpression(Statement statement, Dictionary<string, int>? contextualVariables, [NotNullWhen(true)] out ImmutableArray<CompiledStatement> compiledStatements)
    {
#if UNITY
        using var _1 = _m4.Auto();
#endif

        ImmutableArray<CompiledStatement>.Builder res = ImmutableArray.CreateBuilder<CompiledStatement>(1);

        if (!CompileStatement(statement, out CompiledStatement? compiledStatement))
        {
            compiledStatements = ImmutableArray<CompiledStatement>.Empty;
            return false;
        }

        res.Add(compiledStatement);

        compiledStatements = res.ToImmutable();
        return true;
    }

    void GenerateCode(Uri entryFile, ImmutableHashSet<Uri> cacheHits)
    {
        ImmutableArray<CompiledLabelDeclaration>.Builder globalInstructionLabels = ImmutableArray.CreateBuilder<CompiledLabelDeclaration>();

        foreach (InstructionLabelDeclaration instructionLabel in TopLevelStatements
            .Where(v => !cacheHits.Contains(v.File))
            .SelectMany(v => v.Statements)
            .SelectMany(v => StatementWalker.EnumerateNodes(v, StatementWalkerFilter.FrameOnlyFilter))
            .OfType<InstructionLabelDeclaration>())
        {
            globalInstructionLabels.Add(new CompiledLabelDeclaration()
            {
                Definition = instructionLabel,
                Location = instructionLabel.Location,
            });
        }

        using (StackAuto<CompiledFrame> frame = Frames.PushAuto(new CompiledFrame()
        {
            TemplateArguments = ImmutableDictionary<string, CompiledTemplateArgument>.Empty,
            IsTemplate = false,
            TemplateParameters = ImmutableArray<TemplateParameterDefinition>.Empty,
            CompiledParameters = ImmutableArray<CompiledParameter>.Empty,
            InstructionLabels = globalInstructionLabels.ToImmutable(),
            Scopes = new(),
            CurrentReturnType = ExitCodeType,
            IsTopLevel = true,
            IsEnd = true,
        }))
        {
            using (Frames.Last.Scopes.PushAuto(new Scope(ImmutableArray<CompiledVariableConstant>.Empty)))
            {
                if (Settings.IsExpression)
                {
                    foreach ((ImmutableArray<Statement> statements, Uri file) in TopLevelStatements)
                    {
                        if (cacheHits.Contains(file)) continue;
                        if (file != entryFile) continue;
                        if (!CompileTopLevelStatements(statements, out ImmutableArray<CompiledStatement> v)) continue;
                        CompiledTopLevelStatements.AddRange(v);
                    }
                }
                else if (!Settings.IgnoreTopLevelStatements)
                {
                    foreach ((ImmutableArray<Statement> statements, Uri file) in TopLevelStatements)
                    {
                        if (cacheHits.Contains(file)) continue;
                        if (!CompileTopLevelStatements(statements, out ImmutableArray<CompiledStatement> v)) continue;
                        CompiledTopLevelStatements.AddRange(v);
                    }
                }

                while (true)
                {
                    bool compiledAnything = false;

                    compiledAnything = CompileFunctions(CompiledFunctions) || compiledAnything;
                    compiledAnything = CompileFunctions(CompiledOperators) || compiledAnything;
                    compiledAnything = CompileFunctions(CompiledGeneralFunctions) || compiledAnything;

                    compiledAnything = CompileFunctionTemplates(CompilableFunctions) || compiledAnything;
                    compiledAnything = CompileFunctionTemplates(CompilableOperators) || compiledAnything;
                    compiledAnything = CompileFunctionTemplates(CompilableGeneralFunctions) || compiledAnything;

                    if (!compiledAnything) break;
                }
            }
            if (frame.Value.CapturedParameters.Count > 0 || frame.Value.CapturedVariables.Count > 0) throw new UnreachableException();
        }

        foreach (CompiledVariableDefinition item in Visit(CompiledTopLevelStatements).OfType<CompiledVariableDefinition>())
        {
            if (!item.IsGlobal) continue;
            foreach (CompiledVariableAccess possibleRef in GeneratedFunctions.SelectMany(v => Visit(v.Body)).OfType<CompiledVariableAccess>())
            {
                if (Utils.ReferenceEquals(possibleRef.Variable, item))
                {
                    goto skip;
                }
            }
            item.IsOnlyUsedLocally = true;
        skip:;
        }

        if (Settings.CompileEverything)
        {
            foreach (CompiledFunctionDefinition item in CompiledFunctions)
            {
                if (!item.Definition.IsTemplate) continue;
                CompileFunction(item, null, out _);
            }
        }

        HashSet<CompiledFunction> analyzed = new();
        foreach (CompiledFunction function in GeneratedFunctions)
        {
            if (cacheHits.Contains(function.Function.File)) continue;
            AnalyseFunction(function, analyzed);
        }

        FunctionFlags topLevelFlags = default;
        Location? firstHeapUsageLocation = default;
        CompiledStatement? manualHeapInit = null;

        if (!TryGetBuiltinFunction(BuiltinFunctions.InitializeHeap, ImmutableArray<CompiledExpression>.Empty, entryFile, out FunctionQueryResult<CompiledFunctionDefinition>? heapInitFunction, out PossibleDiagnostic? heapInitFunctionError, AddCompilable))
        {
            heapInitFunction = null;
        }

        foreach (CompiledStatement v in StatementWalker.EnumerateNodes(CompiledTopLevelStatements.Append(GeneratedFunctions.Where(v => v.Function is IExposeable exposeable && exposeable.ExposedFunctionName is not null).Select(v => v.Body)), StatementWalkerFilter.All))
        {
            FunctionFlags flags = GetStatementFlags(v, analyzed);
            if (flags.HasFlag(FunctionFlags.AllocatesMemory) || topLevelFlags.HasFlag(FunctionFlags.DeallocatesMemory))
            {
                firstHeapUsageLocation ??= new Location(new Position(new Range<SinglePosition>(v.Location.Position.Range.Start, v.Location.Position.Range.Start), new Range<int>(v.Location.Position.AbsoluteRange.Start, v.Location.Position.AbsoluteRange.Start)), v.Location.File);
            }
            topLevelFlags |= flags;

            if (heapInitFunction is not null)
            {
                if (v is CompiledFunctionCall compiledFunctionCall && Utils.ReferenceEquals(compiledFunctionCall.Function.Template, heapInitFunction.Function) && TemplateArgumentsEquals(compiledFunctionCall.Function.TemplateArguments, heapInitFunction.TemplateArguments))
                {
                    Diagnostics.Add(DiagnosticAt.Information($"Heap initialization handled manually", v));
                    manualHeapInit = v;
                }
                else if (v is CompiledFunctionReference compiledFunctionReference && Utils.ReferenceEquals(compiledFunctionReference.Function.Template, heapInitFunction.Function) && TemplateArgumentsEquals(compiledFunctionReference.Function.TemplateArguments, heapInitFunction.TemplateArguments))
                {
                    Diagnostics.Add(DiagnosticAt.Information($"Heap initialization handled manually", v));
                    manualHeapInit = v;
                }
            }
        }

        if (manualHeapInit is null && (topLevelFlags.HasFlag(FunctionFlags.AllocatesMemory) || topLevelFlags.HasFlag(FunctionFlags.DeallocatesMemory)))
        {
            if (!firstHeapUsageLocation.HasValue) throw new UnreachableException();

            if (heapInitFunction is null)
            {
                Diagnostics.Add(
                    DiagnosticAt.Error($"Failed to generate heap initialization code", firstHeapUsageLocation.Value)
                    .WithSuberrors(
                        DiagnosticAt.Error($"Function with attribute `[{AttributeConstants.BuiltinIdentifier}(\"{BuiltinFunctions.InitializeHeap}\")]` not found", firstHeapUsageLocation.Value)
                        .WithSuberrors(
                            heapInitFunctionError!.ToError(firstHeapUsageLocation.Value)
                        )
                    )
                );
            }
            else if (!Settings.IgnoreTopLevelStatements)
            {
                FunctionCallExpression c = new(
                    null,
                    new PhantomToken(heapInitFunction.Function.Identifier, TokenType.Identifier, firstHeapUsageLocation.Value.Position),
                    null,
                    ArgumentListExpression.CreateAnonymous(TokenPair.CreateAnonymous(firstHeapUsageLocation.Value.Position, "(", ")"), entryFile),
                    entryFile
                );
                heapInitFunction.Function.AddReference(c);
                if (CompileFunctionCall(c, ImmutableArray<CompiledExpression>.Empty, ImmutableArray<ArgumentExpression>.Empty, heapInitFunction, out CompiledExpression? call))
                {
                    if (!cacheHits.Contains(call.Location.File))
                    {
                        CompiledTopLevelStatements.Insert(0, call);
                    }
                }
                else
                {
                    Diagnostics.Add(DiagnosticAt.Warning($"Heap initialization code not generated", firstHeapUsageLocation.Value));
                }
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Warning($"Heap initialization code not generated because top level statements are ignored by the settings. Use a memory with an already initialized heap when you execute the code.", firstHeapUsageLocation.Value));
            }
        }
    }

    FunctionFlags GetStatementFlags(CompiledStatement statement, HashSet<CompiledFunction> visited)
    {
        static bool IsAllocator(ICompiledFunctionDefinition function) =>
            function is IHaveAttributes haveAttributes
            && haveAttributes.Attributes.TryGetAttribute(AttributeConstants.BuiltinIdentifier, out AttributeDecorator? attribute)
            && attribute.TryGetValue(out string? value)
            && value == BuiltinFunctions.Allocate;

        static bool IsDeallocator(ICompiledFunctionDefinition function) =>
            function is IHaveAttributes haveAttributes
            && haveAttributes.Attributes.TryGetAttribute(AttributeConstants.BuiltinIdentifier, out AttributeDecorator? attribute)
            && attribute.TryGetValue(out string? value)
            && value == BuiltinFunctions.Free;

        CompiledFunction? f;
        FunctionFlags flags = default;
        switch (statement)
        {
            case CompiledLambda v:
            {
                flags |= v.Flags = AnalyseFunction(v.Block, visited);
                break;
            }
            case CompiledVariableAccess v:
            {
                if (v.Variable.IsGlobal)
                {
                    flags |= FunctionFlags.CapturesGlobalVariables;
                }
                break;
            }
            case CompiledFunctionCall v:
            {
                if (IsAllocator(v.Function.Template)) flags |= FunctionFlags.AllocatesMemory;
                if (IsDeallocator(v.Function.Template)) flags |= FunctionFlags.DeallocatesMemory;
                if (GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Function.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Function.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                break;
            }
            case CompiledExternalFunctionCall v:
            {
                if (IsAllocator(v.Declaration)) flags |= FunctionFlags.AllocatesMemory;
                if (IsDeallocator(v.Declaration)) flags |= FunctionFlags.DeallocatesMemory;
                break;
            }
            case CompiledFunctionReference v:
            {
                if (v.Function is ICompiledFunctionDefinition f1 && IsAllocator(f1)) flags |= FunctionFlags.AllocatesMemory;
                if (v.Function is ICompiledFunctionDefinition f2 && IsDeallocator(f2)) flags |= FunctionFlags.DeallocatesMemory;
                if (GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Function.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Function.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                break;
            }
            case CompiledConstructorCall v:
            {
                if (IsAllocator(v.Function.Template)) flags |= FunctionFlags.AllocatesMemory;
                if (IsDeallocator(v.Function.Template)) flags |= FunctionFlags.DeallocatesMemory;
                if (GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Function.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Function.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                break;
            }
            case CompiledCleanup v:
                if (v.Deallocator is not null && GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Deallocator.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Deallocator.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                if (v.Deinitializer is not null && GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Deinitializer.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Deinitializer.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                break;
            case CompiledHeapAllocation v:
                if (GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Allocator.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Allocator.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                break;
            case CompiledDesctructorCall v:
                if (GeneratedFunctions.TryGetValue(w => Utils.ReferenceEquals(w.Function, v.Function.Template) && TemplateArgumentsEquals(w.TemplateArguments, v.Function.TemplateArguments), out f))
                    flags |= AnalyseFunction(f, visited);
                break;
        }
        return flags;
    }

    FunctionFlags AnalyseFunction(CompiledStatement statement, HashSet<CompiledFunction> visited)
    {
        FunctionFlags flags = default;

        foreach (CompiledStatement v in StatementWalker.EnumerateNodes(statement, StatementWalkerFilter.All))
        {
            flags |= GetStatementFlags(v, visited);
        }

        return flags;
    }

    FunctionFlags AnalyseFunction(CompiledFunction function, HashSet<CompiledFunction> visited)
    {
        if (!visited.Add(function)) return function.Flags;
        function.Flags = default;
        return function.Flags = AnalyseFunction(function.Body, visited);
    }
}
