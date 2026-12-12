using Vibrissa.Logging;
using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Source;
using Vibrissa.Tokens;

namespace Vibrissa.Compiler;

public partial class StatementCompiler
{
    readonly HashSet<object> CompilingDefinitionStack = new();

    CompiledStruct CompileStruct(StructDefinition structDefinition)
    {
        if (CompiledStructs.TryGetValue(v => Utils.ReferenceEquals(v.Definition, structDefinition), out CompiledStruct? compiled)) return compiled;

        if (IsSymbolDefined(structDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Symbol `{structDefinition.Identifier}` already exists", structDefinition.Identifier, structDefinition.File));
        }

        GeneralType? parent = null;
        if (structDefinition.ParentAnnotation is not null)
        {
            if (structDefinition.ParentAnnotation.Identifiers.Length > 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Multiple parents not supported yet", structDefinition.ParentAnnotation.Position, structDefinition.File));
            }

            parent = UnknownType.Instance;
        }

        CompiledStruct result;

        if (!CompilingDefinitionStack.Add(structDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Circular dependency", structDefinition));
            result = new CompiledStruct(structDefinition.Fields.ToImmutableArray(v => new CompiledField(UnknownType.Instance, null! /* CompiledStruct constructor will set this */, v)), parent, structDefinition);
            CompiledStructs.Add(result);
            return result;
        }

        if (LanguageConstants.KeywordList.Contains(structDefinition.Identifier.Content))
        { Diagnostics.Add(DiagnosticAt.Error($"Illegal struct name `{structDefinition.Identifier.Content}`", structDefinition.Identifier, structDefinition.File)); }

        structDefinition.Identifier.AnalyzedType = TokenAnalyzedType.Struct;

        if (structDefinition.Template is not null)
        {
            GenericParameters.Push(structDefinition.Template.Parameters);
            foreach (Token templateParameter in structDefinition.Template.Parameters)
            { templateParameter.AnalyzedType = TokenAnalyzedType.TemplateParameterType; }
        }

        ImmutableArray<CompiledField>.Builder compiledFields = ImmutableArray.CreateBuilder<CompiledField>(structDefinition.Fields.Length);

        for (int i = 0; i < structDefinition.Fields.Length; i++)
        {
            FieldDefinition field = structDefinition.Fields[i];

            field.Identifier.AnalyzedType = TokenAnalyzedType.FieldName;

            CompileType(field.Type, out GeneralType? fieldType, Diagnostics);

            compiledFields.Add(new CompiledField(fieldType ?? UnknownType.Instance, null! /* CompiledStruct constructor will set this */, field));
        }

        if (structDefinition.Template is not null)
        { GenericParameters.Pop(); }

        if (structDefinition.ParentAnnotation is not null)
        {
            if (structDefinition.ParentAnnotation.Identifiers.Length > 1)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Multiple parents not supported yet", structDefinition.ParentAnnotation, structDefinition.File));
            }

            if (CompileType(new TypeInstanceSimple(structDefinition.ParentAnnotation.Identifiers[0], structDefinition.File), out parent, Diagnostics))
            {
                if (!parent.Is<StructType>())
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Struct parent must be a struct", structDefinition.ParentAnnotation.Identifiers[0], structDefinition.File));
                }
            }
        }

        CompilingDefinitionStack.Remove(structDefinition);

        result = new CompiledStruct(compiledFields.ToImmutable(), parent, structDefinition);

        foreach (CompiledField compiledField in result.Fields)
        {
            foreach (AttributeDecorator attribute in compiledField.Attributes)
            {
                CompileUserAttribute(compiledField, attribute);
            }
        }

        foreach (AttributeDecorator attribute in result.Attributes)
        {
            CompileUserAttribute(result, attribute);
        }

        CompiledStructs.Add(result);
        return result;
    }

    CompiledAlias CompileAlias(AliasDefinition aliasDefinition)
    {
        if (CompiledAliases.TryGetValue(v => Utils.ReferenceEquals(v.Definition, aliasDefinition), out CompiledAlias? compiled)) return compiled;

        CompiledAlias result;

        if (IsSymbolDefined(aliasDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Symbol `{aliasDefinition.Identifier}` already exists", aliasDefinition.Identifier, aliasDefinition.File));
        }

        if (!CompilingDefinitionStack.Add(aliasDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Circular dependency", aliasDefinition));
            result = new CompiledAlias(new CompiledAnyTypeExpression(aliasDefinition.Value.Location), aliasDefinition);
            CompiledAliases.Add(result);
            return result;
        }

        if (!CompileStatement(aliasDefinition.Value, out CompiledTypeExpression? aliasValue, Diagnostics))
        {
            aliasValue = new CompiledAnyTypeExpression(aliasDefinition.Value.Location);
        }

        CompilingDefinitionStack.Remove(aliasDefinition);

        aliasDefinition.Identifier.AnalyzedType = aliasValue.FinalValue switch
        {
            CompiledPrimitiveTypeExpression => TokenAnalyzedType.BuiltinType,
            CompiledVoidTypeExpression => TokenAnalyzedType.BuiltinType,
            CompiledAnyTypeExpression => TokenAnalyzedType.BuiltinType,
            CompiledEnumTypeExpression => TokenAnalyzedType.Enum,
            CompiledUnresolvedTemplateTypeExpression => TokenAnalyzedType.TemplateParameterType,
            CompiledStructTypeExpression => TokenAnalyzedType.Struct,
            _ => TokenAnalyzedType.Type,
        };

        result = new CompiledAlias(aliasValue, aliasDefinition);
        CompiledAliases.Add(result);
        return result;
    }

    CompiledEnum CompileEnum(EnumDefinition enumDefinition)
    {
        if (CompiledEnums.TryGetValue(v => Utils.ReferenceEquals(v.Definition, enumDefinition), out CompiledEnum? compiled)) return compiled;

        CompiledEnum result;

        if (IsSymbolDefined(enumDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Symbol `{enumDefinition.Identifier}` already exists", enumDefinition.Identifier, enumDefinition.File));
        }

        if (!CompilingDefinitionStack.Add(enumDefinition))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Circular dependency", enumDefinition));
            result = new CompiledEnum(UnknownType.Instance, enumDefinition.Members.ToImmutableArray(v => new CompiledEnumMember(new CompiledConstantValue() { Location = v.Location, SaveValue = true, Type = UnknownType.Instance, Value = CompiledValue.Null }, v)), enumDefinition);
            CompiledEnums.Add(result);
            return result;
        }

        GeneralType? enumType = null;
        if (enumDefinition.Type is not null && !CompileType(enumDefinition.Type, out enumType, Diagnostics))
        {
            enumType = null;
        }

        List<CompiledEnumMember> compiledMembers = new(enumDefinition.Members.Length);

        bool? IsEnumMemberUnique(CompiledValue constantValue, out PossibleDiagnostic? warning)
        {
            foreach (CompiledEnumMember otherMember in compiledMembers)
            {
                if (otherMember.Value is not CompiledConstantValue otherConstantValue)
                {
                    warning = new PossibleDiagnostic($"Cannot check if the enum member is unique, because not all members has a numeric value",
                        new PossibleDiagnostic($"Enum member `{otherMember.Identifier}` doesn't have a numeric value", otherMember));
                    return null;
                }

                if (otherConstantValue.Value == constantValue)
                {
                    warning = new PossibleDiagnostic($"Enum member conflicts with `{otherMember.Identifier}`");
                    return false;
                }
            }

            warning = null;
            return true;
        }

        CompiledExpression? lastValue = null;
        foreach (EnumMemberDefinition member in enumDefinition.Members)
        {
            CompiledExpression? value;
            if (member.Value is null)
            {
                if (lastValue is null)
                {
                    if (enumType is not null
                        && enumType.Is(out PrimitiveType? primitiveEnumType)
                        && primitiveEnumType.RuntimeType != RuntimeType.Null)
                    {
                        lastValue = new CompiledConstantValue()
                        {
                            Value = primitiveEnumType.RuntimeType switch
                            {
                                RuntimeType.Null => throw new UnreachableException(),
                                RuntimeType.U8 => CompiledValue.CreateUnsafe(0, RuntimeType.U8),
                                RuntimeType.I8 => CompiledValue.CreateUnsafe(0, RuntimeType.I8),
                                RuntimeType.U16 => CompiledValue.CreateUnsafe(0, RuntimeType.U16),
                                RuntimeType.I16 => CompiledValue.CreateUnsafe(0, RuntimeType.I16),
                                RuntimeType.U32 => CompiledValue.CreateUnsafe(0, RuntimeType.U32),
                                RuntimeType.I32 => CompiledValue.CreateUnsafe(0, RuntimeType.I32),
                                RuntimeType.F32 => CompiledValue.CreateUnsafe(0, RuntimeType.F32),
                                _ => throw new UnreachableException(),
                            },
                            Type = enumType,
                            Location = member.Location,
                            SaveValue = true,
                        };
                    }
                    else
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Can't guess the enum member value, because there are no previous enum member values", member));
                        continue;
                    }
                }

                if (lastValue is not CompiledConstantValue lastConstValue)
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Can't guess the next enum member value, because the previous one was not a numeric value", member));
                    continue;
                }

                CompiledValue constLastValue = lastConstValue.Value;
                RuntimeType constLastType = constLastValue.Type;

                while (!IsEnumMemberUnique(constLastValue, out _) ?? false)
                {
                    constLastValue += 1;
                }

                if (!constLastValue.TryCast(constLastType, out CompiledValue castedConstLastValue))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Can't cast constant value {constLastValue} of type `{constLastValue.Type}` to `{constLastType}`", member));
                }
                else
                {
                    constLastValue = castedConstLastValue;
                }

                value = new CompiledConstantValue()
                {
                    Type = constLastValue.Type switch
                    {
                        RuntimeType.Null => VoidType.Void,
                        RuntimeType.U8 => PrimitiveType.U8,
                        RuntimeType.I8 => PrimitiveType.I8,
                        RuntimeType.U16 => PrimitiveType.Char,
                        RuntimeType.I16 => PrimitiveType.I16,
                        RuntimeType.U32 => PrimitiveType.U32,
                        RuntimeType.I32 => PrimitiveType.I32,
                        RuntimeType.F32 => PrimitiveType.F32,
                        _ => throw new UnreachableException(),
                    },
                    Value = constLastValue,
                    Location = member.Location.After(),
                    SaveValue = true,
                };
            }
            else if (!CompileExpression(member.Value, out value, enumType))
            {
                continue;
            }

            if (enumType is null)
            {
                enumType = value.Type;
            }
            else if (!IsAssignable(value, enumType, out CompiledExpression? assignedValue, out PossibleDiagnostic? castError, out _))
            {
                Diagnostics.Add(castError.ToError(value));
                value = assignedValue;
            }

            if (TryCompute(value, out CompiledValue constValue, out PossibleDiagnostic? evaluationError))
            {
                if (!enumType.Is(out PrimitiveType? enumPrimitiveType))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Const enum must have a primitive type", enumDefinition.Type?.Location ?? enumDefinition.Location));
                }
                else if (!constValue.TryCast(enumPrimitiveType.RuntimeType, out CompiledValue castedConstantValue))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Can't cast constant value {constValue} of type {constValue.Type} to {enumPrimitiveType}", value));
                    value = new CompiledConstantValue()
                    {
                        Type = constValue.Type switch
                        {
                            RuntimeType.Null => VoidType.Void,
                            RuntimeType.U8 => PrimitiveType.U8,
                            RuntimeType.I8 => PrimitiveType.I8,
                            RuntimeType.U16 => PrimitiveType.Char,
                            RuntimeType.I16 => PrimitiveType.I16,
                            RuntimeType.U32 => PrimitiveType.U32,
                            RuntimeType.I32 => PrimitiveType.I32,
                            RuntimeType.F32 => PrimitiveType.F32,
                            _ => throw new UnreachableException(),
                        },
                        Value = constValue,
                        Location = value.Location,
                        SaveValue = value.SaveValue,
                    };
                }
                else
                {
                    constValue = castedConstantValue;
                    value = new CompiledConstantValue()
                    {
                        Type = enumPrimitiveType,
                        Value = constValue,
                        Location = value.Location,
                        SaveValue = value.SaveValue,
                    };
                }

                IsEnumMemberUnique(constValue, out PossibleDiagnostic? uniqueWarning);
                if (uniqueWarning is not null) Diagnostics.Add(uniqueWarning.ToWarning(member));
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"Enum member value must be a constant", value));
                continue;
            }

            lastValue = value;

            compiledMembers.Add(new CompiledEnumMember(value, member));
        }

        if (enumType is null)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Cannot guess the enum member type", enumDefinition));
            enumType = UnknownType.Instance;
        }

        CompilingDefinitionStack.Remove(enumDefinition);

        result = new CompiledEnum(enumType, compiledMembers.ToImmutableArray(), enumDefinition);
        CompiledEnums.Add(result);
        return result;
    }

    void CompileFunctionAttributes<TCompiledDefinition>(TCompiledDefinition function)
        where TCompiledDefinition : ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        GeneralType type = function.Type;

        foreach (AttributeDecorator attribute in function.Definition.Attributes)
        {
            switch (attribute.Identifier.Content)
            {
                case AttributeConstants.ExternalIdentifier:
                {
                    if (attribute.Parameters.Length != 1)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to attribute `{attribute.Identifier}`: required {1}, passed {attribute.Parameters.Length}", attribute));
                        break;
                    }

                    if (attribute.Parameters[0] is not StringLiteralExpression stringLiteral)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Invalid parameter type for attribute `{attribute.Identifier}` at {0}: expected string", attribute));
                        break;
                    }

                    if (!ExternalFunctions.TryGet(stringLiteral.Value, out IExternalFunction? externalFunction, out PossibleDiagnostic? exception))
                    {
                        if (function.Definition.Block is null) Diagnostics.Add(exception.ToWarning(attribute, function.File));
                        break;
                    }

                    CheckExternalFunctionDeclaration(Settings.RuntimeInfo, function.Definition, externalFunction, type, (function as ICompiledFunctionDefinition).Parameters.ToImmutableArray(v => v.Type), Diagnostics);

                    break;
                }
                case AttributeConstants.BuiltinIdentifier:
                {
                    if (attribute.Parameters.Length != 1)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to attribute `{attribute.Identifier}`: required {1}, passed {attribute.Parameters.Length}", attribute));
                        break;
                    }

                    if (attribute.Parameters[0] is not StringLiteralExpression stringLiteral)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Invalid parameter type for attribute `{attribute.Identifier}` at {0}: expected string", attribute));
                        break;
                    }

                    if (!BuiltinFunctions.Prototypes.TryGetValue(stringLiteral.Value, out BuiltinFunction? builtinFunction))
                    {
                        Diagnostics.Add(DiagnosticAt.Warning($"{AttributeConstants.BuiltinIdentifier} function `{stringLiteral.Value}` not found", attribute, function.File));
                        break;
                    }

                    if (builtinFunction.Parameters.Length != (function as ICompiledFunctionDefinition).Parameters.Length)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to function `{stringLiteral.Value}`", function.Definition.Identifier, function.File));
                    }

                    if (!builtinFunction.Type.Invoke(type))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Wrong type defined for function `{stringLiteral.Value}`", (function as IHaveType)?.Type.Location ?? new Location(function.Definition.Identifier.Position, function.File)));
                    }

                    for (int i = 0; i < builtinFunction.Parameters.Length; i++)
                    {
                        if (i >= (function as ICompiledFunctionDefinition).Parameters.Length) break;

                        Predicate<GeneralType> definedParameterType = builtinFunction.Parameters[i];
                        GeneralType? passedParameterType = (function as ICompiledFunctionDefinition).Parameters[i].Type;

                        if (definedParameterType.Invoke(passedParameterType))
                        { continue; }

                        Diagnostics.Add(DiagnosticAt.Error($"Wrong type of parameter passed to built-in function \"{stringLiteral.Value}\" at index {i}.", function.Definition.Parameters[i].Type, ignoreOnPartialSource: passedParameterType.Equals(UnknownType.Instance)));
                    }
                    break;
                }
                case AttributeConstants.ExposeIdentifier:
                {
                    if (attribute.Parameters.Length == 0)
                    {
                        break;
                    }

                    if (attribute.Parameters.Length != 1)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to attribute `{attribute.Identifier}`: required {1}, passed {attribute.Parameters.Length}", attribute));
                        break;
                    }

                    if (attribute.Parameters[0] is not StringLiteralExpression)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Invalid parameter type for attribute `{attribute.Identifier}` at {0}: expected string", attribute));
                        break;
                    }

                    break;
                }
                default:
                {
                    if (!AttributeConstants.List.Contains(attribute.Identifier.Content)
                        && !CompileUserAttribute(function, attribute))
                    {
                        Diagnostics.Add(DiagnosticAt.Warning($"Attribute `{attribute.Identifier}` not found", attribute.Identifier, attribute.File));
                    }
                    break;
                }
            }
        }
    }

    void CompileVariableAttributes(VariableDefinition variable)
    {
        foreach (AttributeDecorator attribute in variable.Attributes)
        {
            switch (attribute.Identifier.Content)
            {
                case AttributeConstants.ExternalIdentifier:
                {
                    if (attribute.Parameters.Length != 1)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to attribute `{attribute.Identifier}`: required {1}, passed {attribute.Parameters.Length}", attribute));
                        break;
                    }

                    if (attribute.Parameters[0] is not StringLiteralExpression)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Invalid parameter type for attribute `{attribute.Identifier}` at {0}: expected string", attribute));
                        break;
                    }

                    break;
                }
                default:
                {
                    if (!AttributeConstants.List.Contains(attribute.Identifier.Content)
                        && !CompileUserAttribute(variable, attribute))
                    {
                        Diagnostics.Add(DiagnosticAt.Warning($"Attribute `{attribute.Identifier}` not found", attribute.Identifier, attribute.File));
                    }

                    break;
                }
            }
        }
    }

    bool CompileUserAttribute(IHaveAttributes context, AttributeDecorator attribute)
    {
        foreach (UserDefinedAttribute userDefinedAttribute in UserDefinedAttributes)
        {
            if (userDefinedAttribute.Name != attribute.Identifier.Content) continue;

            if (!userDefinedAttribute.CanUseOn.HasFlag(context.AttributeUsageKind))
            { Diagnostics.Add(DiagnosticAt.Error($"Can't use attribute `{attribute.Identifier}` on `{context.GetType().Name}`. Valid usages: {userDefinedAttribute.CanUseOn}", attribute)); }

            if (attribute.Parameters.Length != userDefinedAttribute.Parameters.Length)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Wrong number of arguments passed to attribute `{attribute.Identifier}`: required {userDefinedAttribute.Parameters.Length}, passed {attribute.Parameters.Length}", attribute));
                break;
            }

            for (int i = 0; i < attribute.Parameters.Length; i++)
            {
                if (attribute.Parameters[i].Type != userDefinedAttribute.Parameters[i])
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Invalid parameter type `{attribute.Parameters[i].Type}` for attribute `{attribute.Identifier}` at {i}: expected `{userDefinedAttribute.Parameters[i]}`", attribute));
                }
            }

            if (userDefinedAttribute.Verifier is not null &&
                !userDefinedAttribute.Verifier.Invoke(context, attribute, out PossibleDiagnostic? error))
            {
                Diagnostics.Add(error.ToError(attribute));
            }

            return true;
        }

        return false;
    }

    public static void CheckExternalFunctionDeclaration<TFunction>(RuntimeInfo runtime, TFunction definition, IExternalFunction externalFunction, DiagnosticsCollection diagnostics)
        where TFunction : ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        CheckExternalFunctionDeclaration(runtime, definition.Definition, externalFunction, definition.Type, definition.Parameters.ToImmutableArray(v => v.Type), diagnostics);
    }

    public static void CheckExternalFunctionDeclaration(RuntimeInfo runtime, FunctionThingDefinition definition, IExternalFunction externalFunction, GeneralType returnType, IReadOnlyList<GeneralType> parameterTypes, DiagnosticsCollection diagnostics)
    {
        int passedParametersSize = 0;
        int passedReturnType;

        if (returnType.SameAs(VoidType.Void))
        {
            passedReturnType = 0;
        }
        else if (!FindSize(returnType, out passedReturnType, out PossibleDiagnostic? sizeError, runtime))
        {
            diagnostics.Add(sizeError.ToError(definition));
            return;
        }

        foreach (GeneralType parameter in parameterTypes)
        {
            if (!FindSize(parameter, out int parameterSize, out PossibleDiagnostic? sizeError, runtime))
            {
                diagnostics.Add(sizeError.ToError(definition));
                return;
            }
            passedParametersSize += parameterSize;
        }

        if (externalFunction.ParametersSize != passedParametersSize)
        {
            diagnostics?.Add(DiagnosticAt.Error($"Wrong size of parameters defined ({passedParametersSize}) for external function `{externalFunction.ToReadable()}` {definition.ToReadable()}, expected {externalFunction.ParametersSize}", definition.Identifier, definition.File));
            return;
        }

        if (externalFunction.ReturnValueSize != passedReturnType)
        {
            diagnostics?.Add(DiagnosticAt.Error($"Wrong size of return type defined ({passedReturnType}) for external function `{externalFunction.ToReadable()}` {definition.ToReadable()}, expected {externalFunction.ReturnValueSize}", definition.Identifier, definition.File));
            return;
        }
    }

    bool CompileFunctionDefinition(FunctionDefinition function, CompiledStruct? context, out CompiledFunctionDefinition result)
    {
        if (function.Template is not null)
        {
            GenericParameters.Push(function.Template.Parameters);
            foreach (Token templateParameter in function.Template.Parameters)
            { templateParameter.AnalyzedType = TokenAnalyzedType.TemplateParameterType; }
        }

        bool success = true;

        if (!CompileType(function.Type, out GeneralType? type, Diagnostics)) success = false;

        ImmutableArray<CompiledParameter>.Builder parameters = ImmutableArray.CreateBuilder<CompiledParameter>(function.Parameters.Length);
        foreach (ParameterDefinition item in function.Parameters.Parameters)
        {
            if (!CompileType(item.Type, out GeneralType? parameterType, Diagnostics)) success = false;

            if (item.SpreadOperator is not null && parameterType is not null && !parameterType.Is<ArrayType>())
            {
                Diagnostics.Add(DiagnosticAt.Error($"Spread parameter's type must be an array", item.SpreadOperator, item.File));
            }

            parameters.Add(new CompiledParameter(parameterType ?? UnknownType.Instance, item));
        }

        result = new(
            type ?? UnknownType.Instance,
            parameters.MoveToImmutable(),
            context,
            function
        );

        /*
        if (type.Is(out StructType? structType) &&
            structType.Struct == GeneratorStructDefinition?.Struct)
        {
            List<GeneralType> _parameterTypes = new(parameterTypes.Length + 1)
            {
                new PointerType(new StructType(GetGeneratorState(function).Struct, function.File))
            };
            _parameterTypes.AddRange(parameterTypes);
            parameterTypes = _parameterTypes.ToArray();

            result = new(
                type,
                parameterTypes,
                context,
                new FunctionDefinition(
                    result.Attributes,
                    result.Modifiers,
                    result.TypeToken,
                    result.Identifier,
                    new ParameterDefinitionCollection(
                        Enumerable.Empty<ParameterDefinition>()
                        .Append(new ParameterDefinition(
                            new Token[] { Token.CreateAnonymous(ModifierKeywords.This) },
                            new TypeInstanceReference(new TypeInstanceSimple(Token.CreateAnonymous(GetGeneratorState(function).Struct.Identifier.Content), function.File), Token.CreateAnonymous("*"), function.File),
                            Token.CreateAnonymous("this"),
                            null
                        ))
                        .Append(result.Parameters.Select(v => v))
                        .ToArray(),
                        result.Parameters.Brackets),
                    result.Template,
                    result.File)
            );
        }
        */

        if (function.Template is not null)
        { GenericParameters.Pop(); }

        CompileFunctionAttributes(result);

        return success;
    }

    bool CompileOperatorDefinition(FunctionDefinition function, CompiledStruct? context, [NotNullWhen(true)] out CompiledOperatorDefinition? result)
    {
        result = null;

        if (!CompileType(function.Type, out GeneralType? type, Diagnostics)) return false;

        ImmutableArray<CompiledParameter>.Builder parameters = ImmutableArray.CreateBuilder<CompiledParameter>(function.Parameters.Length);
        foreach (ParameterDefinition item in function.Parameters.Parameters)
        {
            if (!CompileType(item.Type, out GeneralType? parameterType, Diagnostics)) return false;

            if (item.SpreadOperator is not null)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Spread parameter is not allowed on operator definitions", item.SpreadOperator, item.File));
            }

            parameters.Add(new CompiledParameter(parameterType, item));
        }

        result = new(
            type,
            parameters.MoveToImmutable(),
            context,
            function
        );

        CompileFunctionAttributes(result);

        return true;
    }

    bool CompileGeneralFunctionDefinition(GeneralFunctionDefinition function, GeneralType returnType, CompiledStruct context, [NotNullWhen(true)] out CompiledGeneralFunctionDefinition? result)
    {
        result = null;

        if (function.Template is not null)
        {
            Diagnostics.Add(DiagnosticAt.Error("Pleaseee", function.Template.Position, function.File));
        }

        ImmutableArray<CompiledParameter>.Builder parameters = ImmutableArray.CreateBuilder<CompiledParameter>(function.Parameters.Length);
        foreach (ParameterDefinition item in function.Parameters.Parameters)
        {
            if (!CompileType(item.Type, out GeneralType? parameterType, Diagnostics)) return false;

            if (item.SpreadOperator is not null)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Spread parameter's type must be an array", item.SpreadOperator, item.File));
            }

            parameters.Add(new CompiledParameter(parameterType, item));
        }

        result = new(
            returnType,
            parameters.MoveToImmutable(),
            context,
            function
        );

        CompileFunctionAttributes(result);

        return true;
    }

    void AddAST(ParsedFile collectedAST, bool addTopLevelStatements = true) => AddAST(collectedAST.AST, collectedAST.File, addTopLevelStatements);

    void AddAST(ParserResult ast, Uri file, bool addTopLevelStatements = true)
    {
        if (addTopLevelStatements)
        { TopLevelStatements.Add((ast.TopLevelStatements, file)); }

        FunctionDefinitions.AddRange(ast.Functions);
        OperatorDefinitions.AddRange(ast.Operators);
        StructDefinitions.AddRange(ast.Structs);
        AliasDefinitions.AddRange(ast.AliasDefinitions);
        EnumDefinitions.AddRange(ast.EnumDefinitions);
        ConstantDefinitions.AddRange(ast.TopLevelStatements.OfType<VariableDefinition>().Where(v => v.IsConst));
    }

    static bool ThingEquality<TThing1, TThing2>(TThing1 a, TThing2 b)
        where TThing1 : IIdentifiable<Token>, IInFile
        where TThing2 : IIdentifiable<Token>, IInFile
    {
        if (a.Identifier.Content != b.Identifier.Content) return false;
        if (a.File != b.File) return false;
        if (a is ITemplateable ta && b is ITemplateable tb && !TemplateEquality(ta.Template, tb.Template)) return false;
        return true;
    }

    static bool TemplateEquality(TemplateDecorator? a, TemplateDecorator? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        if (a.Parameters.Length != b.Parameters.Length) return false;
        return true;
    }

    static bool FunctionEquality<TFunction>(TFunction a, TFunction b)
        where TFunction : ICompiledFunctionDefinition, ICompiledDefinition<FunctionThingDefinition>
    {
        if (!a.Type.Equals(b.Type)) return false;
        if (!Utils.SequenceEquals(a.Parameters, b.Parameters, (a, b) => a.Type.Equals(b.Type) && (a.Definition.SpreadOperator is null) == (b.Definition.SpreadOperator is null))) return false;
        if (!TemplateEquality(a.Definition.Template, b.Definition.Template)) return false;
        return ThingEquality(a.Definition, b.Definition);
    }

    bool IsSymbolDefined<TThing>(TThing thing)
        where TThing : IIdentifiable<Token>, IInFile
    {
        if (CompiledStructs.Any(other => ThingEquality(other.Definition, thing)))
        { return true; }

        if (CompiledFunctions.Any(other => ThingEquality(other.Definition, thing)))
        { return true; }

        if (CompiledAliases.Any(other => ThingEquality(other.Definition, thing)))
        { return true; }

        if (CompiledEnums.Any(other => ThingEquality(other.Definition, thing)))
        { return true; }

        return false;
    }

    void PurgeInvalidCache(ImmutableHashSet<Uri> cacheHits)
    {
        CompilableFunctions.RemoveAll(v => !cacheHits.Contains(v.Template.File));
        CompilableGeneralFunctions.RemoveAll(v => !cacheHits.Contains(v.Template.File));
        CompilableOperators.RemoveAll(v => !cacheHits.Contains(v.Template.File));
        CompiledAliases.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledEnums.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledFunctions.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledGeneralFunctions.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledGlobalConstants.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledGlobalVariables.RemoveAll(v => !cacheHits.Contains(v.Location.File));
        CompiledOperators.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledStructs.RemoveAll(v => !cacheHits.Contains(v.File));
        CompiledTopLevelStatements.RemoveAll(v => !cacheHits.Contains(v.Location.File));

        AliasDefinitions.RemoveAll(v => !cacheHits.Contains(v.File));
        ConstantDefinitions.RemoveAll(v => !cacheHits.Contains(v.File));
        EnumDefinitions.RemoveAll(v => !cacheHits.Contains(v.File));
        FunctionDefinitions.RemoveAll(v => !cacheHits.Contains(v.File));
        GeneratedFunctions.RemoveAll(v => !cacheHits.Contains(v.Function.File));
        OperatorDefinitions.RemoveAll(v => !cacheHits.Contains(v.File));
        StructDefinitions.RemoveAll(v => !cacheHits.Contains(v.File));
        TopLevelStatements.RemoveAll(v => !cacheHits.Contains(v.File));

        _generatedFunctions.RemoveAll(v => !cacheHits.Contains(v.Template.File));

        //ExternalFunctions
        //ExternalConstants
        //InternalConstants
        //UserDefinedAttributes
        //PreprocessorVariables

        //Diagnostics.Clear();
        GenericParameters.Clear();
        CompilingDefinitionStack.Clear();
        Frames.Clear();
    }

    void CompileDefinitions(ImmutableHashSet<Uri> cacheHits)
    {
        foreach (StructDefinition @struct in StructDefinitions)
        {
            if (cacheHits.Contains(@struct.File)) continue;

            CompileStruct(@struct);
        }

        foreach (AliasDefinition aliasDefinition in AliasDefinitions)
        {
            if (cacheHits.Contains(aliasDefinition.File)) continue;

            CompileAlias(aliasDefinition);
        }

        foreach (EnumDefinition enumDefinition in EnumDefinitions)
        {
            if (cacheHits.Contains(enumDefinition.File)) continue;

            CompileEnum(enumDefinition);
        }

        foreach (FunctionDefinition @operator in OperatorDefinitions)
        {
            if (cacheHits.Contains(@operator.File)) continue;

            if (!CompileOperatorDefinition(@operator, null, out CompiledOperatorDefinition? compiled))
            {
                continue;
            }

            if (CompiledOperators.Any(other => FunctionEquality(compiled, other)))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Operator `{compiled.ToReadable()}` already defined", @operator.Identifier, @operator.File));
                continue;
            }

            CompiledOperators.Add(compiled);
        }

        foreach (FunctionDefinition function in FunctionDefinitions)
        {
            if (cacheHits.Contains(function.File)) continue;

            CompileFunctionDefinition(function, null, out CompiledFunctionDefinition? compiled);

            if (CompiledFunctions.Any(other => FunctionEquality(compiled, other)))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Function `{compiled.ToReadable()}` already defined", function.Identifier, function.File));
                continue;
            }

            CompiledFunctions.Add(compiled);
        }

        foreach (CompiledStruct compiledStruct in CompiledStructs)
        {
            if (cacheHits.Contains(compiledStruct.File)) continue;

            if (compiledStruct.Definition.Template is not null)
            {
                GenericParameters.Push(compiledStruct.Definition.Template.Parameters);
                foreach (Token templateParameter in compiledStruct.Definition.Template.Parameters)
                { templateParameter.AnalyzedType = TokenAnalyzedType.TemplateParameterType; }
            }

            foreach (GeneralFunctionDefinition method in compiledStruct.Definition.GeneralFunctions)
            {
                foreach (ParameterDefinition parameter in method.Parameters.Parameters)
                {
                    if (parameter.Modifiers.Contains(ModifierKeywords.This))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Keyword `{ModifierKeywords.This}` is not valid in the current context", parameter.Identifier, compiledStruct.Definition.File));
                        continue;
                    }
                }

                GeneralType returnType = new StructType(compiledStruct, method.File);

                if (method.Identifier.Content == BuiltinFunctionIdentifiers.Initializer)
                {
                    returnType = VoidType.Void;

                    ImmutableArray<ParameterDefinition> parameters = method.Parameters.Parameters.Insert(0, new ParameterDefinition(
                        ImmutableArray.Create<Token>(new PhantomToken(ModifierKeywords.This)),
                        TypeInstanceReference.CreateAnonymous(TypeInstanceSimple.CreateAnonymous(compiledStruct.Identifier, method.File, compiledStruct.Definition.Template?.Parameters), method.File),
                        new PhantomToken(StatementKeywords.This),
                        null,
                        null,
                        method.File
                    ));

                    GeneralFunctionDefinition copy = new(
                        method.Identifier,
                        method.Modifiers,
                        new ParameterDefinitionCollection(parameters, method.Parameters.Brackets, method.File),
                        method.Block,
                        method.File
                    )
                    {
                        Context = method.Context,
                    };

                    if (!CompileGeneralFunctionDefinition(copy, returnType, compiledStruct, out CompiledGeneralFunctionDefinition? methodWithRef))
                    {
                        continue;
                    }

                    if (CompiledGeneralFunctions.Any(methodWithRef.IsSame))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Function with name `{methodWithRef.ToReadable()}` already defined", method.Identifier, compiledStruct.Definition.File));
                        continue;
                    }

                    CompiledGeneralFunctions.Add(methodWithRef);
                }
                else if (method.Identifier.Content == BuiltinFunctionIdentifiers.Deinitializer)
                {
                    ImmutableArray<ParameterDefinition> parameters = method.Parameters.Parameters.Insert(0, new ParameterDefinition(
                        ImmutableArray.Create<Token>(new PhantomToken(ModifierKeywords.This)),
                        TypeInstanceSimple.CreateAnonymous(compiledStruct.Identifier, method.File, compiledStruct.Definition.Template?.Parameters),
                        new PhantomToken(StatementKeywords.This),
                        null,
                        null,
                        method.File
                    ));

                    GeneralFunctionDefinition copy = new(
                        method.Identifier,
                        method.Modifiers,
                        new ParameterDefinitionCollection(parameters, method.Parameters.Brackets, method.File),
                        method.Block,
                        method.File)
                    {
                        Context = method.Context,
                    };

                    returnType = VoidType.Void;

                    if (!CompileGeneralFunctionDefinition(copy, returnType, compiledStruct, out CompiledGeneralFunctionDefinition? methodWithValue))
                    {
                        continue;
                    }

                    parameters = method.Parameters.Parameters.Insert(0, new ParameterDefinition(
                        ImmutableArray.Create<Token>(new PhantomToken(ModifierKeywords.This)),
                        TypeInstancePointer.CreateAnonymous(TypeInstanceSimple.CreateAnonymous(compiledStruct.Identifier, method.File, compiledStruct.Definition.Template?.Parameters), method.File),
                        new PhantomToken(StatementKeywords.This),
                        null,
                        null,
                        method.File
                    ));

                    copy = new GeneralFunctionDefinition(
                        method.Identifier,
                        method.Modifiers,
                        new ParameterDefinitionCollection(parameters, method.Parameters.Brackets, method.File),
                        method.Block,
                        method.File)
                    {
                        Context = method.Context,
                    };

                    if (!CompileGeneralFunctionDefinition(copy, returnType, compiledStruct, out CompiledGeneralFunctionDefinition? methodWithPointer))
                    {
                        continue;
                    }

                    if (CompiledGeneralFunctions.Any(methodWithValue.IsSame))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Function with name `{methodWithValue.ToReadable()}` already defined", method.Identifier, compiledStruct.Definition.File));
                        continue;
                    }

                    if (CompiledGeneralFunctions.Any(methodWithPointer.IsSame))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Function with name `{methodWithPointer.ToReadable()}` already defined", method.Identifier, compiledStruct.Definition.File));
                        continue;
                    }

                    CompiledGeneralFunctions.Add(methodWithValue);
                    CompiledGeneralFunctions.Add(methodWithPointer);
                }
                else
                {
                    if (!CompileGeneralFunctionDefinition(method, returnType, compiledStruct, out CompiledGeneralFunctionDefinition? methodWithRef))
                    {
                        continue;
                    }

                    if (CompiledGeneralFunctions.Any(methodWithRef.IsSame))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Function with name `{methodWithRef.ToReadable()}` already defined", method.Identifier, compiledStruct.Definition.File));
                        continue;
                    }

                    CompiledGeneralFunctions.Add(methodWithRef);
                }
            }

            foreach (FunctionDefinition method in compiledStruct.Definition.Functions)
            {
                foreach (ParameterDefinition parameter in method.Parameters.Parameters)
                {
                    if (parameter.Modifiers.Contains(ModifierKeywords.This))
                    { Diagnostics.Add(DiagnosticAt.Error($"Keyword `{ModifierKeywords.This}` is not valid in the current context", parameter.Identifier, compiledStruct.Definition.File)); }
                }

                ImmutableArray<ParameterDefinition> parameters = method.Parameters.Parameters.Insert(0, new ParameterDefinition(
                    ImmutableArray.Create<Token>(new PhantomToken(ModifierKeywords.This)),
                    TypeInstanceReference.CreateAnonymous(TypeInstanceSimple.CreateAnonymous(compiledStruct.Identifier, method.File, compiledStruct.Definition.Template?.Parameters), method.File),
                    new PhantomToken(StatementKeywords.This),
                    null,
                    null,
                    method.File
                ));

                FunctionDefinition copy = new(
                    method.Attributes,
                    method.Modifiers,
                    method.Type,
                    method.Identifier,
                    new ParameterDefinitionCollection(parameters, method.Parameters.Brackets, method.File),
                    method.Template,
                    method.Block,
                    method.File)
                {
                    Context = method.Context,
                };

                CompileFunctionDefinition(copy, compiledStruct, out CompiledFunctionDefinition? methodWithPointer);

                if (CompiledFunctions.Any(methodWithPointer.IsSame))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Function with name `{methodWithPointer.ToReadable()}` already defined", method.Identifier, compiledStruct.Definition.File));
                    continue;
                }

                CompiledFunctions.Add(methodWithPointer);
            }

            foreach (FunctionDefinition @operator in compiledStruct.Definition.Operators)
            {
                if (!CompileOperatorDefinition(@operator, null, out CompiledOperatorDefinition? compiled))
                {
                    continue;
                }

                if (CompiledOperators.Any(other => FunctionEquality(compiled, other)))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Operator `{compiled.ToReadable()}` already defined", @operator.Identifier, @operator.File));
                    continue;
                }

                CompiledOperators.Add(compiled);
            }

            if (compiledStruct.Definition.Template is not null)
            { GenericParameters.Pop(); }
        }

        foreach (VariableDefinition variableDeclaration in ConstantDefinitions)
        {
            if (cacheHits.Contains(variableDeclaration.File)) continue;
            if (CompiledGlobalConstants.Any(v => Utils.ReferenceEquals(v.Definition, variableDeclaration))) continue;
            if (!CompileConstant(variableDeclaration, out CompiledVariableConstant? result)) continue;
            CompiledGlobalConstants.Add(result);
        }
    }

    public CompilerResult CompileFile(string file)
    {
        SourceCodeManagerResult res = SourceCodeManager.Collect(file, Diagnostics, Settings.GetSourceManagerSettings() with { PreprocessorVariables = PreprocessorVariables }, Logger);

        ImmutableHashSet<Uri> cacheHits = IsCached ? res.CacheHits : ImmutableHashSet<Uri>.Empty;

        PurgeInvalidCache(cacheHits);

        foreach (ParsedFile parsedFile in res.ParsedFiles)
        {
            if (cacheHits.Contains(parsedFile.File)) continue;
            AddAST(parsedFile, parsedFile.File != res.ResolvedEntry);
        }

        foreach (ParsedFile parsedFile in res.ParsedFiles)
        {
            if (cacheHits.Contains(parsedFile.File)) continue;
            if (parsedFile.File != res.ResolvedEntry) continue;
            TopLevelStatements.Add((parsedFile.AST.TopLevelStatements, parsedFile.File));
        }

        // This should not be null ...
        if (res.ResolvedEntry is null) throw new InternalExceptionWithoutContext($"I can't really explain this error ...");

        if (Diagnostics.HasErrors)
        { return CompilerResult.MakeEmpty(res.ResolvedEntry); }

        return CompileInternal(res.ResolvedEntry, res.ParsedFiles, compileDefinitions: true, cacheHits);
    }

    public CompilerResult CompileFiles(ReadOnlySpan<string> files)
    {
        SourceCodeManagerResult res = SourceCodeManager.CollectMultiple(files, Diagnostics, Settings.GetSourceManagerSettings() with { PreprocessorVariables = PreprocessorVariables }, Logger);

        ImmutableHashSet<Uri> cacheHits = IsCached ? res.CacheHits : ImmutableHashSet<Uri>.Empty;

        PurgeInvalidCache(cacheHits);

        foreach (ParsedFile parsedFile in res.ParsedFiles)
        {
            if (cacheHits.Contains(parsedFile.File)) continue;
            AddAST(parsedFile, parsedFile.File != res.ResolvedEntry);
        }

        foreach (ParsedFile parsedFile in res.ParsedFiles)
        {
            if (cacheHits.Contains(parsedFile.File)) continue;
            if (parsedFile.File != res.ResolvedEntry) continue;
            TopLevelStatements.Add((parsedFile.AST.TopLevelStatements, parsedFile.File));
        }

        // This should not be null ...
        if (res.ResolvedEntry is null) throw new InternalExceptionWithoutContext($"I can't really explain this error ...");
        return CompileInternal(res.ResolvedEntry, res.ParsedFiles, compileDefinitions: true, cacheHits);
    }

    CompilerResult CompileExpressionInternal(string expression, CompilerResult previous)
    {
        Uri entryFile = new("void:///");

        TokenizerResult expressionTokens = Tokenizer.Tokenize(
            expression,
            Diagnostics,
            entryFile,
            Settings.TokenizerSettings
        );

        ParserResult expressionAst = Parser.ParseExpression(expressionTokens.Tokens, entryFile, Diagnostics);

        ParsedFile parsedExpression = new(entryFile, null, expressionTokens, expressionAst, new ImportIndex(), expression);

        if (expressionAst.Usings.Any())
        {
            Diagnostics.Add(DiagnosticAt.Error($"Cannot import files from an interactive expression", expressionAst.Usings.First()));
            return CompilerResult.MakeEmpty(entryFile);
        }

        PurgeInvalidCache(ImmutableHashSet<Uri>.Empty);

        foreach (ParsedFile item in previous.RawTokens)
        {
            AddAST(item, false);
        }

        CompiledStructs.Set(previous.Structs);
        CompiledAliases.Set(previous.Aliases);
        CompiledEnums.Set(previous.Enums);
        CompiledOperators.Set(previous.OperatorDefinitions);
        CompiledFunctions.Set(previous.FunctionDefinitions);
        CompiledGeneralFunctions.Set(previous.GeneralFunctionDefinitions);

        //if (parsedExpression.AST.TopLevelStatements.Length > 1)
        //{
        //    Diagnostics.Add(DiagnosticAt.Error($"Expression should consists of one value only", parsedExpression.AST.TopLevelStatements[1]));
        //    return CompilerResult.MakeEmpty(entryFile);
        //}
        //else if (parsedExpression.AST.TopLevelStatements.Length == 0)
        //{
        //    Diagnostics.Add(DiagnosticAt.Error($"Expression doesn't have any values", new Location(Position.Zero, entryFile)));
        //    return CompilerResult.MakeEmpty(entryFile);
        //}

        if (parsedExpression.AST.Functions.Length > 0) { Diagnostics.Add(DiagnosticAt.Error($"No function definitions allowed", parsedExpression.AST.Functions[0])); }
        if (parsedExpression.AST.Operators.Length > 0) { Diagnostics.Add(DiagnosticAt.Error($"No operator definitions allowed", parsedExpression.AST.Operators[0])); }
        if (parsedExpression.AST.AliasDefinitions.Length > 0) { Diagnostics.Add(DiagnosticAt.Error($"No alias definitions allowed", new Location(parsedExpression.AST.AliasDefinitions[0].Position, parsedExpression.AST.AliasDefinitions[0].File))); }
        if (parsedExpression.AST.EnumDefinitions.Length > 0) { Diagnostics.Add(DiagnosticAt.Error($"No enum definitions allowed", new Location(parsedExpression.AST.EnumDefinitions[0].Position, parsedExpression.AST.EnumDefinitions[0].File))); }
        if (parsedExpression.AST.Structs.Length > 0) { Diagnostics.Add(DiagnosticAt.Error($"No struct definitions allowed", new Location(parsedExpression.AST.Structs[0].Position, parsedExpression.AST.Structs[0].File))); }

        TopLevelStatements.Add((parsedExpression.AST.TopLevelStatements, parsedExpression.File));

        return CompileInternal(entryFile, ImmutableArray.Create(parsedExpression), compileDefinitions: false, ImmutableHashSet<Uri>.Empty);
    }

#if UNITY
    static readonly Unity.Profiling.ProfilerMarker _m3 = new("Vibrissa.Compiler");
#endif
    CompilerResult CompileInternal(Uri entryFile, ImmutableArray<ParsedFile> parsedFiles, bool compileDefinitions, ImmutableHashSet<Uri> cacheHits)
    {
#if UNITY
        using var _1 = _m3.Auto();
#endif

        using (Frames.PushAuto(CompiledFrame.Empty))
        {
            if (compileDefinitions) CompileDefinitions(cacheHits);

            GenerateCode(entryFile, cacheHits);
        }

        return new CompilerResult(
            parsedFiles,
            CompiledFunctions.ToImmutableArray(),
            CompiledGeneralFunctions.ToImmutableArray(),
            CompiledOperators.ToImmutableArray(),
            CompiledAliases.ToImmutableArray(),
            CompiledEnums.ToImmutableArray(),
            ExternalFunctions,
            CompiledStructs.ToImmutableArray(),
            TopLevelStatements.ToImmutableArray(),
            entryFile,
            Settings.IsExpression,
            CompiledTopLevelStatements.ToImmutable(),
            CompiledGlobalConstants.ToImmutableArray(),
            GeneratedFunctions.ToImmutableArray()
        );
    }

    public static CompilerResult CompileFiles(
        ReadOnlySpan<string> files,
        CompilerSettings settings,
        DiagnosticsCollection diagnostics,
        ITraceLogger? logger = null)
    {
        StatementCompiler compiler = new(settings, diagnostics, logger);
        return compiler.CompileFiles(files);
    }

    public static CompilerResult CompileFile(
        string file,
        CompilerSettings settings,
        DiagnosticsCollection diagnostics,
        ITraceLogger? logger = null)
    {
        StatementCompiler compiler = new(settings, diagnostics, logger);
        return compiler.CompileFile(file);
    }

    public static CompilerResult CompileExpression(
        string expression,
        CompilerSettings settings,
        DiagnosticsCollection diagnostics,
        CompilerResult previous,
        ITraceLogger? logger = null)
    {
        StatementCompiler compiler = new(settings, diagnostics, logger);
        return compiler.CompileExpressionInternal(expression, previous);
    }
}
