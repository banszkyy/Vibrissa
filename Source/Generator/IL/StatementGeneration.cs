#pragma warning disable IDE0060 // Remove unused parameter

using System.Reflection;
using System.Reflection.Emit;
using Vibrissa.Compiler;
using Vibrissa.Generators.MSIL.Reflection;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;

namespace Vibrissa.Generators.MSIL;

[RequiresUnreferencedCode("Complex")]
public partial class CodeGeneratorForIL : CodeGenerator
{
    readonly Dictionary<CompiledVariableDefinition, LocalBuilder> LocalBuilders = new();
    readonly Stack<Label> LoopLabels = new();
    readonly List<(TemplateInstance<ICompiledFunctionDefinition> Function, DynamicMethod Builder)> FunctionBuilders = new();
    readonly Dictionary<CompiledLabelDeclaration, Label> EmittedLabels = new();
    readonly ModuleBuilder Module;

    public readonly List<string>? Builders;

    void GenerateDeallocator(CompiledCleanup cleanup, ILProxy il, ref bool successful)
    {
        if (cleanup.Deallocator is null) return;

        /*

        if (cleanup.Deallocator.ExternalFunctionName is not null)
        {
            Diagnostics.Add(Diagnostic.Error($"External deallocator not supported", cleanup));
            successful = false;
            return;
        }

        if (cleanup.Deallocator.ReturnSomething)
        {
            Diagnostics.Add(Diagnostic.Error($"Deallocator should not return anything", cleanup));
            successful = false;
            return;
        }

        if (!EmitFunction(cleanup.Deallocator, out DynamicMethod? function))
        {
            //Diagnostics.Add(Diagnostic.Internal($"Failed to emit function `{cleanup.Deallocator}`", cleanup));
            successful = false;
            return;
        }

        if (function.GetParameters().Length != 1)
        {
            Diagnostics.Add(Diagnostic.Internal($"Invalid deallocator", cleanup));
            successful = false;
            return;
        }

        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Call, function);
        */
    }

    void GenerateDestructor(CompiledCleanup cleanup, ILProxy il, ref bool successful)
    {
        if (StatementCompiler.AllowDeallocate(cleanup.TrashType))
        {
            if (cleanup.Deinitializer is null)
            {
                GenerateDeallocator(cleanup, il, ref successful);
                return;
            }
        }
        else
        {
            if (cleanup.Deinitializer is null)
            { return; }
        }

        if (!EmitFunction(cleanup.Deinitializer.Template, cleanup.Deinitializer.TemplateArguments, out DynamicMethod? function))
        {
            //Diagnostics.Add(DiagnosticAt.Internal($"Failed to emit function `{cleanup.Deinitializer}`", cleanup));
            successful = false;
            return;
        }

        if (function.GetParameters().Length != 1)
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Invalid deinitializer", cleanup));
            successful = false;
            return;
        }

        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Call, function);

        if (StatementCompiler.AllowDeallocate(cleanup.TrashType))
        {
            GenerateDeallocator(cleanup, il, ref successful);
        }
    }

    void EmitStatement(CompiledConstantValue statement, ILProxy il, ref bool successful)
    {
        switch (statement.Type.FinalValue)
        {
            case PrimitiveType v:
                switch (v.Type)
                {
                    case PrimitiveTypeKind.U8: EmitValue(statement.Value.U8, il); return;
                    case PrimitiveTypeKind.I8: EmitValue(statement.Value.I8, il); return;
                    case PrimitiveTypeKind.U16: EmitValue(statement.Value.U16, il); return;
                    case PrimitiveTypeKind.I16: EmitValue(statement.Value.I16, il); return;
                    case PrimitiveTypeKind.I32: EmitValue(statement.Value.I32, il); return;
                    case PrimitiveTypeKind.U32: EmitValue(statement.Value.I32, il); return;
                    case PrimitiveTypeKind.F32: EmitValue(statement.Value.F32, il); return;
                    case PrimitiveTypeKind.U64: EmitValue((ulong)statement.Value.U32, il); return;
                    case PrimitiveTypeKind.I64: EmitValue((long)statement.Value.I32, il); return;
                    default: throw new UnreachableException();
                }
            case PointerType:
            case FunctionType:
                il.Emit(OpCodes.Ldnull);
                return;
            default:
                throw new NotImplementedException(statement.Type.FinalValue.GetType().Name);
        }
    }
    void EmitStatement(CompiledReturn statement, ILProxy il, ref bool successful)
    {
        if (statement.Value is not null)
        {
            EmitStatement(statement.Value, il, ref successful);
        }
        il.Emit(OpCodes.Ret);
    }
    void EmitStatement(CompiledBinaryOperatorCall statement, ILProxy il, ref bool successful)
    {
        switch (statement.Operator)
        {
            case "+":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Add);
                return;
            }
            case "-":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Sub);
                return;
            }
            case "*":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Mul);
                return;
            }
            case "/":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Div);
                return;
            }
            case "%":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Rem);
                return;
            }
            case "&":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.And);
                return;
            }
            case "|":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Or);
                return;
            }
            case "^":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Xor);
                return;
            }
            case "<<":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Shl);
                return;
            }
            case ">>":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Shr);
                return;
            }
            case "<":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);

                Label labelTrue = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                il.Emit(OpCodes.Blt, labelTrue);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelTrue);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }
            case ">":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);

                Label labelTrue = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                il.Emit(OpCodes.Bgt, labelTrue);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelTrue);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }
            case "<=":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);

                Label labelTrue = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                il.Emit(OpCodes.Ble, labelTrue);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelTrue);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }
            case ">=":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);

                Label labelTrue = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                il.Emit(OpCodes.Bge, labelTrue);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelTrue);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }
            case "==":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);

                Label labelTrue = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                il.Emit(OpCodes.Beq, labelTrue);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelTrue);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }
            case "!=":
            {
                EmitStatement(statement.Left, il, ref successful);
                EmitStatement(statement.Right, il, ref successful);

                Label labelFalse = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                il.Emit(OpCodes.Beq, labelFalse);

                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelFalse);
                il.Emit(OpCodes.Ldc_I4_0);

                il.MarkLabel(labelEnd);

                return;
            }
            case "&&":
            {
                Label labelFalse = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                EmitStatement(statement.Left, il, ref successful);
                il.Emit(OpCodes.Brfalse, labelFalse);

                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Brfalse, labelFalse);

                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelFalse);
                il.Emit(OpCodes.Ldc_I4_0);

                il.MarkLabel(labelEnd);

                return;
            }
            case "||":
            {
                Label labelTrue = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                EmitStatement(statement.Left, il, ref successful);
                il.Emit(OpCodes.Brtrue, labelTrue);

                EmitStatement(statement.Right, il, ref successful);
                il.Emit(OpCodes.Brtrue, labelTrue);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelTrue);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }
        }

        Diagnostics.Add(DiagnosticAt.Error($"Unimplemented binary operator `{statement.Operator}`", statement));
        successful = false;
        return;
    }
    void EmitStatement(CompiledUnaryOperatorCall statement, ILProxy il, ref bool successful)
    {
        switch (statement.Operator)
        {
            case CompiledUnaryOperatorCall.LogicalNOT:
            {
                Label labelFalse = il.DefineLabel();
                Label labelEnd = il.DefineLabel();

                EmitStatement(statement.Expression, il, ref successful);
                il.Emit(OpCodes.Brfalse, labelFalse);

                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Br, labelEnd);

                il.MarkLabel(labelFalse);
                il.Emit(OpCodes.Ldc_I4_1);

                il.MarkLabel(labelEnd);

                return;
            }

            case CompiledUnaryOperatorCall.UnaryMinus:
            {
                EmitStatement(statement.Expression, il, ref successful);
                il.Emit(OpCodes.Neg);

                return;
            }

            case CompiledUnaryOperatorCall.UnaryPlus:
            {
                EmitStatement(statement.Expression, il, ref successful);

                return;
            }

            case CompiledUnaryOperatorCall.BinaryNOT:
            {
                EmitStatement(statement.Expression, il, ref successful);
                il.Emit(OpCodes.Not);

                return;
            }
        }

        Diagnostics.Add(DiagnosticAt.Error($"Unimplemented unary operator `{statement.Operator}`", statement));
        successful = false;
        return;
    }
    void EmitStatement(CompiledVariableDefinition statement, ILProxy il, ref bool successful)
    {
        if (statement.IsGlobal && !statement.IsOnlyUsedLocally)
        {
            //Diagnostics.Add(Diagnostic.CriticalNoBreak($"Global variables not supported", statement));
            //successful = false;

            if (!EmittedGlobalVariables.TryGetValue(statement, out FieldInfo? field))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Variable `{statement.Identifier}` wasn't emitted for some reason", statement, successful));
                successful = false;
                return;
            }

            if (statement.InitialValue is not null)
            {
                EmitStatement(statement.InitialValue, il, ref successful);
                il.Emit(OpCodes.Stsfld, field);
            }
        }
        else
        {
            if (LocalBuilders.ContainsKey(statement)) return;
            if (!ToType(statement.Type, out Type? type, out PossibleDiagnostic? typeError))
            {
                Diagnostics.Add(typeError.ToError(statement));
                successful = false;
                return;
            }

            LocalBuilder local = LocalBuilders[statement] = il.DeclareLocal(type);
            if (statement.InitialValue is not null)
            {
                switch (statement.InitialValue)
                {
                    case CompiledConstructorCall constructorCall:
                        EmitStatement(constructorCall, il, ref successful, local);
                        break;
                    case CompiledStackAllocation compiledStackAllocation:
                        EmitStatement(compiledStackAllocation, il, ref successful, local);
                        break;
                    default:
                        EmitStatement(statement.InitialValue, il, ref successful);
                        StoreLocal(il, local.LocalIndex);
                        break;
                }
            }
        }
    }
    void EmitStatement(CompiledVariableAccess statement, ILProxy il, ref bool successful)
    {
        if (statement.Variable.IsGlobal && !statement.Variable.IsOnlyUsedLocally)
        {
            //Diagnostics.Add(Diagnostic.CriticalNoBreak($"Global variables not supported", statement));
            //successful = false;

            if (!EmittedGlobalVariables.TryGetValue(statement.Variable, out FieldInfo? field))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Variable `{statement.Variable.Identifier}` wasn't emitted for some reason", statement, successful));
                successful = false;
                return;
            }

            il.Emit(OpCodes.Ldsfld, field);
            return;
        }

        if (!LocalBuilders.TryGetValue(statement.Variable, out LocalBuilder? local))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Variable `{statement.Variable.Identifier}` wasn't emitted for some reason", statement, successful));
            successful = false;
            return;
        }

        LoadLocal(il, local.LocalIndex);
    }
    void EmitStatement(CompiledParameterAccess statement, ILProxy il, ref bool successful)
    {
        if (!GetParameterIndex(statement.Parameter, out int parameterIndex, out PossibleDiagnostic? error))
        {
            Diagnostics.Add(error.ToError(statement));
            successful = false;
            return;
        }

        LoadArgument(il, parameterIndex);
    }
    void EmitStatement(CompiledFieldAccess statement, ILProxy il, ref bool successful)
    {
        CompiledExpression _object = statement.Object;

        if (!_object.Type.Is(out IReferenceType? objectType))
        {
            _object = new CompiledGetReference()
            {
                Of = _object,
                Type = ((objectType = new PointerType(_object.Type)) as PointerType)!,
                Location = _object.Location,
                SaveValue = true,
            };
        }

        EmitStatement(_object, il, ref successful);

        while (objectType.To.Is(out IReferenceType? indirectPointer))
        {
            il.Emit(OpCodes.Ldind_Ref);
            objectType = indirectPointer;
        }

        if (objectType.To.Is(out StructType? structType))
        {
            if (!ToType(structType, out Type? type, out PossibleDiagnostic? typeError))
            {
                Diagnostics.Add(typeError.ToError(statement));
                successful = false;
                return;
            }

            FieldInfo? field = type.GetField(statement.Field.Identifier);
            if (field is null)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Field `{statement.Field.Identifier}` not found in type `{type}`", _object));
                successful = false;
                return;
            }
            il.Emit(OpCodes.Ldfld, field);
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.Error($"This should be a struct", statement.Object));
            successful = false;
            return;
        }
    }
    void EmitStatement(CompiledFunctionCall statement, ILProxy il, ref bool successful)
    {
        if (statement.Function.Template is CompiledFunctionDefinition compiledFunction &&
            compiledFunction.Definition.BuiltinFunctionName == "free")
        {
            return;
        }

        if (!EmitFunction(statement.Function.Template, statement.Function.TemplateArguments, out DynamicMethod? function))
        {
            //Diagnostics.Add(DiagnosticAt.Internal($"Failed to emit function `{statement.Function}`", statement, @break: false));
            successful = false;
            return;
        }

        ParameterInfo[] parameters = function.GetParameters();

        if (parameters.Length != statement.Arguments.Length)
        {
            Diagnostics.Add(
                DiagnosticAt.Internal($"Invalid DynamicMethod signature generated", statement)
                .WithSuberrors(DiagnosticAt.Internal($"Generated {parameters.Length} parameters instead of {statement.Arguments.Length}", statement))
            );
            successful = false;
            return;
        }

        for (int i = 0; i < statement.Arguments.Length; i++)
        {
            if (!ToType(statement.Arguments[i].Type, out Type? argumentType, out PossibleDiagnostic? argumentTypeError))
            {
                Diagnostics.Add(argumentTypeError.ToError(statement.Arguments[i]));
                successful = false;
            }
            else if (!parameters[i].ParameterType.IsAssignableFrom(argumentType))
            {
                Diagnostics.Add(
                    DiagnosticAt.Internal($"Invalid DynamicMethod signature generated", statement)
                    .WithSuberrors(DiagnosticAt.Internal($"Generated {parameters[i].ParameterType} but it's passing {argumentType}", statement.Arguments[i]))
                );
                successful = false;
            }
            EmitStatement(statement.Arguments[i].Value, il, ref successful);
        }

        il.Emit(OpCodes.Call, function);

        if (!statement.SaveValue && function.ReturnType != typeof(void))
        {
            il.Emit(OpCodes.Pop);
        }
    }
    void EmitStatement(CompiledExternalFunctionCall statement, ILProxy il, ref bool successful)
    {
        switch (statement.Function)
        {
            case ExternalFunctionSync f:
            {
                if (f.UnmarshaledCallback.Method.IsStatic)
                {
                    foreach (CompiledArgument item in statement.Arguments)
                    {
                        EmitStatement(item.Value, il, ref successful);
                    }
                    il.Emit(OpCodes.Call, f.UnmarshaledCallback.GetMethodInfo());

                    return;
                }

                // fixme test 70 & 71
                if (f.UnmarshaledCallback.Target is not null)
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Non-static external functions not supported", statement, false));
                    successful = false;
                    return;

                    /*
                    int i = DelegateTargets.IndexOf(f.UnmarshaledCallback.Target);
                    if (i == -1)
                    {
                        i = DelegateTargets.Count;
                        DelegateTargets.Add(f.UnmarshaledCallback.Target);
                    }

                    il.Emit(OpCodes.Ldsflda, GlobalContextType_Targets);
                    EmitValue(i, il);
                    il.Emit(OpCodes.Ldelem_Ref);

                    foreach (CompiledArgument item in statement.Arguments)
                    {
                        EmitStatement(item.Value, il, ref successful);
                    }
                    il.Emit(OpCodes.Call, f.UnmarshaledCallback.GetMethodInfo());

                    return;
                    */
                }

                Diagnostics.Add(DiagnosticAt.Internal($"Invalid external function", statement));
                successful = false;
                return;
            }
            case ExternalFunctionStub:
                Diagnostics.Add(DiagnosticAt.Error($"Can't call an external function stub", statement, false));
                successful = false;
                return;
            default:
                Diagnostics.Add(DiagnosticAt.Error($"{statement.Function.GetType()} external functions not supported", statement));
                successful = false;
                return;
        }
    }
    void EmitStatement(CompiledSetter setter, ILProxy il, ref bool successful)
    {
        switch (setter.Target)
        {
            case CompiledVariableAccess v: EmitSetter(v, setter.Value, il, ref successful); break;
            case CompiledParameterAccess v: EmitSetter(v, setter.Value, il, ref successful); break;
            case CompiledFieldAccess v: EmitSetter(v, setter.Value, il, ref successful); break;
            case CompiledDereference v: EmitSetter(v, setter.Value, il, ref successful); break;
            case CompiledElementAccess v: EmitSetter(v, setter.Value, il, ref successful); break;
            case CompiledRegisterAccess v: EmitSetter(v, setter.Value, il, ref successful); break;
            default: throw new UnreachableException(setter.Target.GetType().Name);
        }
    }
    void EmitSetter(CompiledVariableAccess statement, CompiledExpression value, ILProxy il, ref bool successful)
    {
        if (statement.Variable.IsGlobal && !statement.Variable.IsOnlyUsedLocally)
        {
            //Diagnostics.Add(Diagnostic.CriticalNoBreak($"Global variables not supported", statement));
            //successful = false;

            if (!EmittedGlobalVariables.TryGetValue(statement.Variable, out FieldInfo? field))
            {
                Diagnostics.Add(DiagnosticAt.Error($"Variable `{statement.Variable.Identifier}` wasn't emitted for some reason", statement, successful));
                successful = false;
                return;
            }

            EmitStatement(value, il, ref successful);
            il.Emit(OpCodes.Stsfld, field);
            return;
        }

        if (!LocalBuilders.TryGetValue(statement.Variable, out LocalBuilder? local))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Variable `{statement.Variable.Identifier}` wasn't emitted for some reason", statement, successful));
            successful = false;
            return;
        }

        switch (value)
        {
            case CompiledConstructorCall constructorCall:
                EmitStatement(constructorCall, il, ref successful, local);
                break;
            case CompiledStackAllocation stackAllocation:
                EmitStatement(stackAllocation, il, ref successful, local);
                break;
            default:
                EmitStatement(value, il, ref successful);
                StoreLocal(il, local.LocalIndex);
                break;
        }
    }
    void EmitSetter(CompiledParameterAccess statement, CompiledExpression value, ILProxy il, ref bool successful)
    {
        EmitStatement(value, il, ref successful);

        if (!GetParameterIndex(statement.Parameter, out int parameterIndex, out PossibleDiagnostic? error))
        {
            Diagnostics.Add(error.ToError(statement));
            successful = false;
            return;
        }

        il.Emit(OpCodes.Starg, parameterIndex);
    }
    void EmitSetter(CompiledFieldAccess statement, CompiledExpression value, ILProxy il, ref bool successful)
    {
        CompiledExpression _object = statement.Object;

        if (!_object.Type.Is(out IReferenceType? objectType))
        {
            _object = new CompiledGetReference()
            {
                Of = _object,
                Type = ((objectType = new PointerType(_object.Type)) as PointerType)!,
                Location = _object.Location,
                SaveValue = true,
            };
        }

        EmitStatement(_object, il, ref successful);

        while (objectType.To.Is(out IReferenceType? indirectPointer))
        {
            il.Emit(OpCodes.Ldind_Ref);
            objectType = indirectPointer;
        }

        if (objectType.To.Is(out StructType? structType))
        {
            if (!ToType(structType, out Type? type, out PossibleDiagnostic? typeError))
            {
                Diagnostics.Add(typeError.ToError(statement));
                successful = false;
                return;
            }

            FieldInfo? field = type.GetField(statement.Field.Identifier);
            if (field is null)
            {
                Diagnostics.Add(DiagnosticAt.Error($"Field `{statement.Field.Identifier}` not found in type `{type}`", _object));
                successful = false;
                return;
            }

            EmitStatement(value, il, ref successful);
            il.Emit(OpCodes.Stfld, field);
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.Error($"This should be a struct", statement.Object));
            successful = false;
        }
    }
    void EmitSetter(CompiledDereference statement, CompiledExpression value, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowPointers)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Pointers are banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        EmitStatement(statement.Address, il, ref successful);
        EmitStatement(value, il, ref successful);
        if (!statement.Address.Type.Is(out IReferenceType? reference))
        {
            Diagnostics.Add(DiagnosticAt.Error($"This should be a reference type", statement.Address));
            successful = false;
            return;
        }

        if (!StoreIndirect(reference.To, il, out PossibleDiagnostic? error))
        {
            Diagnostics.Add(error.ToError(statement.Address));
            successful = false;
            return;
        }
    }
    void EmitSetter(CompiledElementAccess statement, CompiledExpression value, ILProxy il, ref bool successful)
    {
        if (statement.Base.Type.Is(out IReferenceType? basePointerType) &&
            basePointerType.To.Is(out ArrayType? baseArrayType))
        {
            if (!ToType(baseArrayType.Of, out _, out PossibleDiagnostic? typeError))
            {
                Diagnostics.Add(typeError.ToError(statement.Base));
                successful = false;
                return;
            }

            EmitStatement(statement.Base, il, ref successful);

            EmitStatement(statement.Index, il, ref successful);

            if (!FindSize(baseArrayType.Of, out int elementSize, out typeError))
            {
                Diagnostics.Add(typeError.ToError(statement.Base));
                successful = false;
                return;
            }
            if (elementSize != 1)
            {
                EmitValue(elementSize, il);

                il.Emit(OpCodes.Mul);
                il.Emit(OpCodes.Add);
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Element size is 1 byte 😀", statement.Base));
                il.Emit(OpCodes.Add);
            }

            EmitStatement(value, il, ref successful);

            if (!StoreIndirect(baseArrayType.Of, il, out PossibleDiagnostic? loadIndirectError))
            {
                Diagnostics.Add(loadIndirectError.ToError(statement));
                successful = false;
                return;
            }

            return;
        }

        if (statement.Base.Type.Is(out baseArrayType))
        {
            EmitInlineArrayElementRef(statement.Base, statement.Index, il, ref successful);

            EmitStatement(value, il, ref successful);

            if (!StoreIndirect(baseArrayType.Of, il, out PossibleDiagnostic? storeIndirectError))
            {
                Diagnostics.Add(storeIndirectError.ToError(statement));
                successful = false;
                return;
            }

            return;
        }

        Debugger.Break();
        Diagnostics.Add(DiagnosticAt.Error($"Unimplemented index setter {statement.Base.Type}[{statement.Index.Type}]", statement));
        successful = false;
    }
    void EmitSetter(CompiledRegisterAccess statement, CompiledExpression value, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"Direct register access isn't supported in MSIL", statement, false));
    }
    void EmitStatement(CompiledDereference statement, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowPointers)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Pointers are banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        EmitStatement(statement.Address, il, ref successful);

        if (!statement.Address.Type.Is(out IReferenceType? reference))
        {
            Diagnostics.Add(DiagnosticAt.Error($"This should be a reference type", statement.Address));
            successful = false;
            return;
        }

        if (!LoadIndirect(reference.To, il, out PossibleDiagnostic? error))
        {
            Diagnostics.Add(error.ToError(statement.Address));
            successful = false;
            return;
        }
    }
    void EmitStatement(CompiledWhileLoop statement, ILProxy il, ref bool successful)
    {
        Label loopStart = il.DefineLabel();
        Label loopEnd = il.DefineLabel();

        LoopLabels.Push(loopEnd);

        il.MarkLabel(loopStart);
        EmitStatement(statement.Condition, il, ref successful);
        il.Emit(OpCodes.Brfalse, loopEnd);

        EmitStatement(statement.Body, il, ref successful);

        il.Emit(OpCodes.Br, loopStart);
        il.MarkLabel(loopEnd);

        if (LoopLabels.Pop() != loopEnd)
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Something went wrong ...", statement));
            successful = false;
        }
    }
    void EmitStatement(CompiledForLoop statement, ILProxy il, ref bool successful)
    {
        if (statement.Initialization is not null)
        {
            EmitStatement(statement.Initialization, il, ref successful);
        }

        Label loopStart = il.DefineLabel();
        Label loopEnd = il.DefineLabel();

        LoopLabels.Push(loopEnd);

        il.MarkLabel(loopStart);

        if (statement.Condition is not null)
        {
            EmitStatement(statement.Condition, il, ref successful);
            il.Emit(OpCodes.Brfalse, loopEnd);
        }

        EmitStatement(statement.Body, il, ref successful);

        if (statement.Step is not null)
        {
            EmitStatement(statement.Step, il, ref successful);
        }

        il.Emit(OpCodes.Br, loopStart);

        il.MarkLabel(loopEnd);

        if (LoopLabels.Pop() != loopEnd)
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Something went wrong ...", statement));
            successful = false;
        }
    }
    void EmitStatement(CompiledIf statement, ILProxy il, ref bool successful)
    {
        Label labelEnd = il.DefineLabel();

        CompiledBranch? current = statement;
        while (current is not null)
        {
            switch (current)
            {
                case CompiledIf _if:
                    Label labelNext = il.DefineLabel();

                    EmitStatement(_if.Condition, il, ref successful);
                    il.Emit(OpCodes.Brfalse, labelNext);

                    EmitStatement(_if.Body, il, ref successful);
                    il.Emit(OpCodes.Br, labelEnd);

                    il.MarkLabel(labelNext);

                    current = _if.Next;
                    break;

                case CompiledElse _else:
                    EmitStatement(_else.Body, il, ref successful);

                    current = null;
                    break;

                default:
                    throw new UnreachableException();
            }
        }

        il.MarkLabel(labelEnd);
    }
    void EmitStatement(CompiledBreak statement, ILProxy il, ref bool successful)
    {
        if (LoopLabels.Count == 0)
        {
            Diagnostics.Add(DiagnosticAt.Error($"You can only break in a loop", statement));
            successful = false;
            return;
        }

        il.Emit(OpCodes.Br, LoopLabels.Last);
    }
    void EmitStatement(CompiledContinue statement, ILProxy il, ref bool successful)
    {
        if (LoopLabels.Count == 0)
        {
            Diagnostics.Add(DiagnosticAt.Error($"You can only continue in a loop", statement));
            successful = false;
            return;
        }
        throw new NotImplementedException();
        //il.Emit(OpCodes.Br, LoopLabels.Last);
    }
    void EmitStatement(CompiledBlock statement, ILProxy il, ref bool successful)
    {
        foreach (CompiledStatement v in statement.Statements)
        {
            EmitStatement(v, il, ref successful);
        }
    }
    void EmitStatement(CompiledGetReference statement, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowPointers)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Pointers are banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        switch (statement.Of)
        {
            case CompiledVariableAccess v:
                if (v.Variable.IsGlobal && !v.Variable.IsOnlyUsedLocally)
                {
                    //Diagnostics.Add(Diagnostic.CriticalNoBreak($"Global variables not supported", statement));
                    //successful = false;

                    if (!EmittedGlobalVariables.TryGetValue(v.Variable, out FieldInfo? field))
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Variable `{v.Variable.Identifier}` wasn't emitted for some reason", statement, successful));
                        successful = false;
                        return;
                    }

                    il.Emit(OpCodes.Ldsflda, field);
                    return;
                }

                if (!LocalBuilders.TryGetValue(v.Variable, out LocalBuilder? local))
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Variable `{v.Variable.Identifier}` not compiled", statement, successful));
                    successful = false;
                    return;
                }

                il.Emit(OpCodes.Ldloca_S, local);
                break;
            case CompiledParameterAccess v:
            {
                if (!GetParameterIndex(v.Parameter, out int parameterIndex, out PossibleDiagnostic? error))
                {
                    Diagnostics.Add(error.ToError(v.Parameter));
                    successful = false;
                    return;
                }

                il.Emit(OpCodes.Ldarga_S, parameterIndex);
                break;
            }
            case CompiledFieldAccess v:
                CompiledExpression _object = v.Object;

                if (!_object.Type.Is(out PointerType? objectType))
                {
                    _object = new CompiledGetReference()
                    {
                        Of = _object,
                        Type = objectType = new PointerType(_object.Type),
                        Location = _object.Location,
                        SaveValue = true,
                    };
                }

                EmitStatement(_object, il, ref successful);

                while (objectType.To.Is(out PointerType? indirectPointer))
                {
                    il.Emit(OpCodes.Ldind_Ref);
                    objectType = indirectPointer;
                }

                if (objectType.To.Is(out StructType? structType))
                {
                    if (!ToType(structType, out Type? type, out PossibleDiagnostic? typeError))
                    {
                        Diagnostics.Add(typeError.ToError(statement));
                        successful = false;
                        return;
                    }

                    FieldInfo? field = type.GetField(v.Field.Identifier);
                    if (field is null)
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Field `{v.Field.Identifier}` not found in type `{type}`", _object));
                        successful = false;
                        return;
                    }
                    il.Emit(OpCodes.Ldflda, field);
                }
                else
                {
                    Diagnostics.Add(DiagnosticAt.Error($"This should be a struct", v.Object));
                    successful = false;
                }
                break;
            case CompiledElementAccess v:
                if (v.Base.Type.Is(out PointerType? basePointerType) &&
                    basePointerType.To.Is(out ArrayType? baseArrayType))
                {
                    if (baseArrayType.Of.SameAs(PrimitiveType.Char))
                    {
                        Diagnostics.Add(DiagnosticAt.Internal($"Nah", statement));
                        successful = false;
                        break;
                    }

                    if (!ToType(baseArrayType.Of, out Type? elementType, out PossibleDiagnostic? typeError))
                    {
                        Diagnostics.Add(typeError.ToError(v.Base));
                        successful = false;
                        break;
                    }

                    EmitStatement(v.Base, il, ref successful);
                    EmitStatement(v.Index, il, ref successful);
                    EmitValue(SizeOf(elementType), il);
                    il.Emit(OpCodes.Mul);
                    il.Emit(OpCodes.Add);

                    break;
                }

                if (v.Base.Type.Is<ArrayType>())
                {
                    EmitInlineArrayElementRef(v.Base, v.Index, il, ref successful);
                    break;
                }

                Diagnostics.Add(DiagnosticAt.Error($"This should be an array", v.Base));
                successful = false;
                break;
            default:
                Debugger.Break();
                Diagnostics.Add(DiagnosticAt.Error($"Can't get the address of `{statement.Of}` (`{statement.Of.GetType().Name}`)", statement.Of));
                successful = false;
                break;
        }
    }
    void EmitStatement(CompiledHeapAllocation statement, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowHeap)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Heap is banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        if (!statement.TypeExpression.Is(out CompiledPointerTypeExpression? pointerType))
        {
            Diagnostics.Add(DiagnosticAt.Internal("What", statement));
            successful = false;
            return;
        }

        switch (pointerType.To.FinalValue)
        {
            case CompiledArrayTypeExpression arrayType:
            {
                if (!ToType(arrayType.Of, out Type? type, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(statement));
                    successful = false;
                    return;
                }

                if (arrayType.Length is null)
                {
                    Diagnostics.Add(DiagnosticAt.Internal($"The array's length must be specified", statement));
                    successful = false;
                    return;
                }

                EmitStatement(arrayType.Length, il, ref successful);
                il.Emit(OpCodes.Newarr, type);
                EmitValue(0, il);
                il.Emit(OpCodes.Ldelema, type);
                return;
            }

            case CompiledStructTypeExpression structType:
            {
                if (!ToType(structType, out Type? type, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(statement));
                    successful = false;
                    return;
                }

                ConstructorInfo? constructor = type.GetConstructor(Array.Empty<Type>());

                if (constructor is null)
                {
                    Diagnostics.Add(DiagnosticAt.Internal($"Type `{type}` doesn't have a parameterless constructor", statement));
                    successful = false;
                    return;
                }

                il.Emit(OpCodes.Newobj, constructor);
                il.Emit(OpCodes.Box, type);
                il.Emit(OpCodes.Dup);
                il.Emit(OpCodes.Initobj, type);
                return;
            }

            case CompiledPrimitiveTypeExpression primitiveType:
            {
                if (!EmitDefaultValue(primitiveType.Type, il, out PossibleDiagnostic? defaultValueError))
                {
                    Diagnostics.Add(defaultValueError.ToError(statement));
                    successful = false;
                    return;
                }

                if (!ToType(primitiveType, out Type? type, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(statement));
                    successful = false;
                    return;
                }

                il.Emit(OpCodes.Box, type);
                return;
            }

            default:
                throw new UnreachableException(pointerType.To.FinalValue.GetType().Name);

        }
    }
    void EmitStatement(CompiledReinterpretation statement, ILProxy il, ref bool successful)
    {
        if (statement.TypeExpression.Is(out CompiledPointerTypeExpression? resultPointerType) &&
            statement.Value is CompiledFunctionCall allocatorCaller &&
            allocatorCaller.Function.Template is CompiledFunctionDefinition allocatorCallee &&
            allocatorCallee.Definition.BuiltinFunctionName == "alloc" &&
            allocatorCaller.Arguments.Length == 1)
        {
            if (allocatorCaller.Arguments[0].Value is CompiledSizeof sizeofArgument)
            {
                if (sizeofArgument.Of.Is(out CompiledArrayTypeExpression? sizeofArrayType))
                {
                    if (!resultPointerType.To.Is(out CompiledArrayTypeExpression? resultArrayType) ||
                        !resultArrayType.Of.SameAs(sizeofArrayType.Of))
                    {
                        Diagnostics.Add(DiagnosticAt.Internal($"Invalid heap allocation types", sizeofArgument));
                        successful = false;
                        return;
                    }

                    EmitStatement(new CompiledHeapAllocation()
                    {
                        Allocator = allocatorCaller.Function.UnsafeTo<CompiledFunctionDefinition>(),
                        Location = statement.Location,
                        SaveValue = statement.SaveValue,
                        Type = statement.Type,
                        TypeExpression = resultPointerType,
                    }, il, ref successful);
                }
                else
                {
                    if (!resultPointerType.To.SameAs(sizeofArgument.Of))
                    {
                        Diagnostics.Add(DiagnosticAt.Internal($"Invalid heap allocation types", sizeofArgument));
                        successful = false;
                        return;
                    }

                    EmitStatement(new CompiledHeapAllocation()
                    {
                        Allocator = allocatorCaller.Function.UnsafeTo<CompiledFunctionDefinition>(),
                        Location = statement.Location,
                        SaveValue = statement.SaveValue,
                        Type = statement.Type,
                        TypeExpression = resultPointerType,
                    }, il, ref successful);
                }
                return;
            }
            else if (allocatorCaller.Arguments[0].Value is CompiledConstantValue valueArgument)
            {
                if (!FindSize(resultPointerType.To, out int size, out PossibleDiagnostic? sizeError))
                {
                    Diagnostics.Add(sizeError.ToError(statement));
                    successful = false;
                    return;
                }

                if (!valueArgument.Type.SameAs(PrimitiveType.I32))
                {
                    Diagnostics.Add(DiagnosticAt.Internal($"Invalid heap allocation sizes", statement));
                    successful = false;
                    return;
                }

                if (valueArgument.Value.I32 != size)
                {
                    Diagnostics.Add(DiagnosticAt.Internal($"Invalid heap allocation sizes", statement));
                    successful = false;
                    return;
                }

                EmitStatement(new CompiledHeapAllocation()
                {
                    Allocator = allocatorCaller.Function.UnsafeTo<CompiledFunctionDefinition>(),
                    Location = statement.Location,
                    SaveValue = statement.SaveValue,
                    Type = statement.Type,
                    TypeExpression = resultPointerType,
                }, il, ref successful);
                return;
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"Unrecognised allocation", allocatorCaller, successful));
                successful = false;
                return;
            }
        }

        if (statement.Value.Type.SameAs(statement.Type))
        {
            EmitStatement(statement.Value, il, ref successful);
            return;
        }

        if (statement.Type.SameAs(PrimitiveType.I32) &&
            statement.Value.Type.SameAs(PrimitiveType.F32))
        {
            EmitStatement(statement.Value, il, ref successful);
            il.Emit(OpCodes.Call, ((Func<float, int>)BitConverter.SingleToInt32Bits).Method);
            if (!statement.SaveValue) il.Emit(OpCodes.Pop);
            return;
        }

#if !NETSTANDARD
        if (statement.Type.SameAs(PrimitiveType.U32) &&
            statement.Value.Type.SameAs(PrimitiveType.F32))
        {
            EmitStatement(statement.Value, il, ref successful);
            il.Emit(OpCodes.Call, ((Func<float, uint>)BitConverter.SingleToUInt32Bits).Method);
            if (!statement.SaveValue) il.Emit(OpCodes.Pop);
            return;
        }
#endif

        if (statement.Type.SameAs(PrimitiveType.F32) &&
            statement.Value.Type.SameAs(PrimitiveType.I32))
        {
            EmitStatement(statement.Value, il, ref successful);
            il.Emit(OpCodes.Call, ((Func<int, float>)BitConverter.Int32BitsToSingle).Method);
            if (!statement.SaveValue) il.Emit(OpCodes.Pop);
            return;
        }

        if (statement.Value.Type.Is(out PointerType? fromTypeP) &&
            statement.Type.Is(out PointerType? toTypeP))
        {
            if (ToType(fromTypeP, out Type? fromTypePT, out _) &&
                ToType(toTypeP, out Type? toTypePT, out _) &&
                IsUnmanaged(fromTypePT) &&
                IsUnmanaged(toTypePT))
            {
                EmitStatement(statement.Value, il, ref successful);
                if (!fromTypePT.Equals(toTypePT))
                {
                    if (Settings.AllowUnsafePointers)
                    {
                        Diagnostics.Add(DiagnosticAt.Warning($"Type `{fromTypePT}` doesn't equal to `{toTypePT}` (reinterpreting `{statement.Value.Type.FinalValue}` as `{statement.Type.FinalValue}`)", statement));
                    }
                    else
                    {
                        Diagnostics.Add(DiagnosticAt.Error($"Type `{fromTypePT}` doesn't equal to `{toTypePT}` (reinterpreting `{statement.Value.Type.FinalValue}` as `{statement.Type.FinalValue}`)", statement));
                        successful = false;
                    }
                }
                return;
            }
        }

        if (statement.Value is CompiledConstantValue fromValue &&
            statement.Type.Is(out toTypeP) &&
            CompiledValue.IsZero(fromValue.Value))
        {
            il.Emit(OpCodes.Ldnull);
            return;
        }

        if (statement.Value.Type.SameAs(PrimitiveType.I32) &&
            statement.Type.Is(out toTypeP))
        {
            if (ToType(toTypeP, out Type? toTypePT, out _) &&
                IsUnmanaged(toTypePT))
            {
                EmitStatement(statement.Value, il, ref successful);
                il.Emit(OpCodes.Conv_I);
                if (Settings.AllowUnsafePointers)
                {
                    Diagnostics.Add(DiagnosticAt.Warning($"Reinterpreting integer value as a pointer (casting {statement.Value.Type} to {statement.Type})", statement));
                }
                else
                {
                    Diagnostics.Add(DiagnosticAt.Error($"Reinterpreting integer value as a pointer (casting {statement.Value.Type} to {statement.Type})", statement));
                    successful = false;
                }
                return;
            }
        }

        if (statement.Value.Type.Is(out PrimitiveType? fromTypeB) &&
            statement.Type.Is(out PrimitiveType? toTypeB) &&
            FindBitWidth(fromTypeB, out BitWidth fromTypeBW, out _) &&
            FindBitWidth(toTypeB, out BitWidth toTypeBW, out _) &&
            fromTypeBW == toTypeBW)
        {
            EmitStatement(statement.Value, il, ref successful);
            return;
        }

        EmitStatement(statement.Value, il, ref successful);
        Diagnostics.Add(DiagnosticAt.Internal($"Reinterpretations are unsafe (tried to reinterpret `{statement.Value.Type}` as `{statement.Type}`)", statement, false));
        successful = false;
    }
    void EmitStatement(CompiledCast statement, ILProxy il, ref bool successful)
    {
        EmitStatement(statement.Value, il, ref successful);
        switch (statement.Type.FinalValue)
        {
            case PrimitiveType v:
                switch (v.Type)
                {
                    case PrimitiveTypeKind.U8: il.Emit(OpCodes.Conv_U1); break;
                    case PrimitiveTypeKind.I8: il.Emit(OpCodes.Conv_I1); break;
                    case PrimitiveTypeKind.U16: il.Emit(OpCodes.Conv_U2); break;
                    case PrimitiveTypeKind.I16: il.Emit(OpCodes.Conv_I2); break;
                    case PrimitiveTypeKind.U32: il.Emit(OpCodes.Conv_U4); break;
                    case PrimitiveTypeKind.I32: il.Emit(OpCodes.Conv_I4); break;
                    case PrimitiveTypeKind.U64: il.Emit(OpCodes.Conv_U8); break;
                    case PrimitiveTypeKind.I64: il.Emit(OpCodes.Conv_I8); break;
                    case PrimitiveTypeKind.F32: il.Emit(OpCodes.Conv_R4); break;
                    default: throw new UnreachableException(v.Type.ToString());
                }
                break;
            default:
                successful = false;
                Diagnostics.Add(DiagnosticAt.Error($"Unimplemented casting type `{statement.Type.FinalValue}`", statement));
                break;
        }
    }
    void EmitStatement(CompiledCrash statement, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowCrash)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Crashing is banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        switch (statement.Value)
        {
            case CompiledString compiledStringInstance:
                il.Emit(OpCodes.Ldstr, compiledStringInstance.Value);
                il.Emit(OpCodes.Newobj, typeof(RuntimeException).GetConstructor(new Type[] { typeof(string) })!);
                il.Emit(OpCodes.Throw);
                break;
            case CompiledStackString stackStringInstance:
                il.Emit(OpCodes.Ldstr, stackStringInstance.Value);
                il.Emit(OpCodes.Newobj, typeof(RuntimeException).GetConstructor(new Type[] { typeof(string) })!);
                il.Emit(OpCodes.Throw);
                break;
            case CompiledConstantValue compiledEvaluatedValue:
                il.Emit(OpCodes.Ldstr, compiledEvaluatedValue.Value.ToStringValue() ?? string.Empty);
                il.Emit(OpCodes.Newobj, typeof(RuntimeException).GetConstructor(new Type[] { typeof(string) })!);
                il.Emit(OpCodes.Throw);
                break;
            default:
                Diagnostics.Add(DiagnosticAt.Internal($"Unimplemented crash reason value", statement.Value));
                successful = false;
                break;
        }
    }
    void EmitStatement(CompiledSizeof statement, ILProxy il, ref bool successful)
    {
        if (!FindSize(statement.Of, out int size, out PossibleDiagnostic? error))
        {
            Diagnostics.Add(error.ToError(statement));
            successful = false;
            return;
        }

        EmitValue(size, il);
    }
    void EmitStatement(CompiledDelete statement, ILProxy il, ref bool successful)
    {
        EmitStatement(statement.Value, il, ref successful);
        GenerateDestructor(statement.Cleanup, il, ref successful);
        il.Emit(OpCodes.Pop);
    }
    void EmitStatement(CompiledConstructorCall statement, ILProxy il, ref bool successful, LocalBuilder? destination = null)
    {
        if (!EmitFunction(statement.Function.Template, statement.Function.TemplateArguments, out DynamicMethod? function))
        {
            //Diagnostics.Add(DiagnosticAt.Internal($"Failed to emit function `{statement.Function}`", statement));
            successful = false;
            return;
        }

        if (statement.Object is CompiledStackAllocation stackAllocation)
        {
            if (destination is null)
            {
                if (!ToType(statement.Object.Type, out Type? type, out PossibleDiagnostic? error))
                {
                    Diagnostics.Add(error.ToError(statement.Object));
                    successful = false;
                    return;
                }

                destination = il.DeclareLocal(type);
                EmitStatement(statement, il, ref successful, destination);
                LoadLocal(il, destination.LocalIndex);
                return;
            }

            EmitStatement(stackAllocation, il, ref successful, destination);

            il.Emit(OpCodes.Ldloca_S, destination.LocalIndex);
            for (int i = 0; i < statement.Arguments.Length; i++)
            {
                EmitStatement(statement.Arguments[i].Value, il, ref successful);
            }

            il.Emit(OpCodes.Call, function);

            if (function.ReturnType != typeof(void))
            {
                il.Emit(OpCodes.Pop);
            }
        }
        else
        {
            if (destination is null)
            {
                destination = il.DeclareLocal(typeof(nint));
                EmitStatement(statement, il, ref successful, destination);
                LoadLocal(il, destination.LocalIndex);
                return;
            }

            if (!statement.Object.Type.Is<PointerType>())
            {
                Diagnostics.Add(DiagnosticAt.Internal($"This should be a pointer", statement.Object));
                successful = false;
                return;
            }

            EmitStatement(statement.Object, il, ref successful);

            StoreLocal(il, destination.LocalIndex);

            LoadLocal(il, destination.LocalIndex);
            for (int i = 0; i < statement.Arguments.Length; i++)
            {
                EmitStatement(statement.Arguments[i].Value, il, ref successful);
            }

            il.Emit(OpCodes.Call, function);

            if (function.ReturnType != typeof(void))
            {
                il.Emit(OpCodes.Pop);
            }
        }

        if (!statement.Initialization.IsEmpty) throw new NotImplementedException();
    }
    void EmitStatement(CompiledStackAllocation statement, ILProxy il, ref bool successful, LocalBuilder? destination = null)
    {
        switch (statement.Type)
        {
            case StructType v:
            {
                if (!ToType(v, out Type? type, out PossibleDiagnostic? typeError))
                {
                    Diagnostics.Add(typeError.ToError(statement));
                    successful = false;
                    return;
                }

                if (destination is not null)
                {
                    il.Emit(OpCodes.Ldloca_S, destination.LocalIndex);
                    il.Emit(OpCodes.Initobj, type);

                    foreach (CompiledInitializationItem item in statement.Initialization)
                    {
                        il.Emit(OpCodes.Ldloca_S, destination.LocalIndex);
                        EmitStatement(item.Value, il, ref successful);

                        FieldInfo? field = type.GetField(item.Field.Identifier);
                        if (field is null)
                        {
                            Diagnostics.Add(DiagnosticAt.Error($"Field `{item.Field.Identifier}` not found in type `{type}`", item));
                            successful = false;
                            return;
                        }
                        il.Emit(OpCodes.Stfld, field);
                    }
                }
                else
                {
                    LocalBuilder local = il.DeclareLocal(type);
                    il.Emit(OpCodes.Ldloca_S, local.LocalIndex);
                    il.Emit(OpCodes.Initobj, type);

                    foreach (CompiledInitializationItem item in statement.Initialization)
                    {
                        il.Emit(OpCodes.Ldloca_S, local.LocalIndex);
                        EmitStatement(item.Value, il, ref successful);

                        FieldInfo? field = type.GetField(item.Field.Identifier);
                        if (field is null)
                        {
                            Diagnostics.Add(DiagnosticAt.Error($"Field `{item.Field.Identifier}` not found in type `{type}`", item));
                            successful = false;
                            return;
                        }
                        il.Emit(OpCodes.Stfld, field);
                    }

                    LoadLocal(il, local.LocalIndex);
                }

                break;
            }
            default:
            {
                Diagnostics.Add(DiagnosticAt.Internal($"Only structs supported for stack allocations", statement));
                successful = false;
                break;
            }
        }
    }
    void EmitStatement(CompiledString statement, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowHeap)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Heap is banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        if (statement.IsUTF8)
        {
            Type elementType = typeof(byte);
            int elementSize = sizeof(byte);
            byte[] bytes = Encoding.UTF8.GetBytes(statement.Value);

            EmitValue(bytes.Length + 1, il);
            il.Emit(OpCodes.Newarr, elementType);
            EmitValue(0, il);
            il.Emit(OpCodes.Ldelema, elementType);

            for (int i = 0; i < bytes.Length; i++)
            {
                il.Emit(OpCodes.Dup);
                if (i != 0)
                {
                    EmitValue(i * elementSize, il);
                    il.Emit(OpCodes.Add);
                }
                EmitValue(bytes[i], il);
                if (!StoreIndirect(elementType, il, out PossibleDiagnostic? storeIndirectError))
                {
                    Diagnostics.Add(storeIndirectError.ToError(statement));
                    successful = false;
                    return;
                }
            }
        }
        else
        {
            Type elementType = typeof(char);
            int elementSize = sizeof(char);

            EmitValue(statement.Value.Length + 1, il);
            il.Emit(OpCodes.Newarr, elementType);
            EmitValue(0, il);
            il.Emit(OpCodes.Ldelema, elementType);

            for (int i = 0; i < statement.Value.Length; i++)
            {
                il.Emit(OpCodes.Dup);
                if (i != 0)
                {
                    EmitValue(i * elementSize, il);
                    il.Emit(OpCodes.Add);
                }
                EmitValue(statement.Value[i], il);
                if (!StoreIndirect(elementType, il, out PossibleDiagnostic? storeIndirectError))
                {
                    Diagnostics.Add(storeIndirectError.ToError(statement));
                    successful = false;
                    return;
                }
            }
        }
    }
    void EmitStatement(CompiledElementAccess statement, ILProxy il, ref bool successful)
    {
        if (statement.Base.Type.Is(out IReferenceType? basePointerType) &&
            basePointerType.To.Is(out ArrayType? baseArrayType))
        {
            if (!ToType(baseArrayType.Of, out _, out PossibleDiagnostic? typeError))
            {
                Diagnostics.Add(typeError.ToError(statement.Base));
                successful = false;
                return;
            }

            EmitStatement(statement.Base, il, ref successful);

            if (statement.Index is CompiledConstantValue evaluatedIndex && evaluatedIndex.Value == 0)
            {
                Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Index 0", statement.Base));
            }
            else
            {
                EmitStatement(statement.Index, il, ref successful);

                if (!FindSize(baseArrayType.Of, out int elementSize, out typeError))
                {
                    Diagnostics.Add(typeError.ToError(statement.Base));
                    successful = false;
                    return;
                }

                if (elementSize != 1)
                {
                    EmitValue(elementSize, il);

                    il.Emit(OpCodes.Mul);
                    il.Emit(OpCodes.Add);
                }
                else
                {
                    Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Element size is 1 byte 😀", statement.Base));
                    il.Emit(OpCodes.Add);
                }
            }

            if (!LoadIndirect(baseArrayType.Of, il, out PossibleDiagnostic? loadIndirectError))
            {
                Diagnostics.Add(loadIndirectError.ToError(statement));
                successful = false;
                return;
            }

            return;
        }

        if (statement.Base.Type.Is(out baseArrayType))
        {
            EmitInlineArrayElementRef(statement.Base, statement.Index, il, ref successful);

            if (!LoadIndirect(baseArrayType.Of, il, out PossibleDiagnostic? loadIndirectError))
            {
                Diagnostics.Add(loadIndirectError.ToError(statement));
                successful = false;
                return;
            }

            return;
        }

        Diagnostics.Add(DiagnosticAt.Error($"This should be an array", statement.Base));
        successful = false;
    }
    void EmitStatement(CompiledFunctionReference statement, ILProxy il, ref bool successful)
    {
        if (!Settings.AllowPointers)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Pointers are banned by the generator settings", statement, false));
            successful = false;
            return;
        }

        //var function = GetOrEmitFunctionSignature(statement.Function);
        //il.Emit(OpCodes.Ldftn, function);

        Diagnostics.Add(DiagnosticAt.Error($"Function address getters not supported", statement, successful));
        successful = false;
    }
    void EmitStatement(CompiledRuntimeCall statement, ILProxy il, ref bool successful)
    {
        for (int i = 0; i < statement.Arguments.Length; i++)
        {
            EmitStatement(statement.Arguments[i].Value, il, ref successful);
        }

        EmitStatement(statement.Function, il, ref successful);

        il.Emit(OpCodes.Calli);

        if (!statement.SaveValue && !statement.Function.Type.SameAs(VoidType.Void))
        {
            il.Emit(OpCodes.Pop);
        }
    }
    void EmitStatement(CompiledGoto statement, ILProxy il, ref bool successful)
    {
        if (statement.Value is CompiledLabelReference instructionLabelAddressGetter)
        {
            if (!EmittedLabels.TryGetValue(instructionLabelAddressGetter.InstructionLabel, out Label label))
            {
                label = EmittedLabels[instructionLabelAddressGetter.InstructionLabel] = il.DefineLabel();
            }
            il.Emit(OpCodes.Jmp, label);
            return;
        }
        else
        {
            successful = false;
        }
    }
    void EmitStatement(CompiledLabelDeclaration statement, ILProxy il, ref bool successful)
    {
        if (!EmittedLabels.TryGetValue(statement, out Label label))
        {
            return;
        }
        il.MarkLabel(label);
    }
    void EmitStatement(CompiledRegisterAccess statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"Direct register access isn't supported in MSIL", statement, false));
    }
    void EmitStatement(CompiledLabelReference statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"Label references aren't supported in MSIL", statement, false));
    }
    void EmitStatement(CompiledList statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"Arrays on stack isn't supported in MSIL", statement, false));
    }
    void EmitStatement(CompiledStackString statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"Strings on stack isn't supported in MSIL", statement, false));
    }
    void EmitStatement(CompiledLambda statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"bleh", statement, false));
    }
    void EmitStatement(CompiledCompilerVariableAccess statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"Internal variables aren't supported in MSIL", statement, false));
    }
    void EmitStatement(CompiledEnumMemberAccess statement, ILProxy il, ref bool successful)
    {
        EmitStatement(statement.EnumMember.Value, il, ref successful);
    }
    void EmitStatement(CompiledPack statement, ILProxy il, ref bool successful)
    {
        successful = false;
        Diagnostics.Add(DiagnosticAt.Error($"bleh", statement, false));
    }
    void EmitStatement(CompiledStatement statement, ILProxy il, ref bool successful)
    {
        switch (statement)
        {
            case CompiledEmptyStatement: break;
            case CompiledReturn v: EmitStatement(v, il, ref successful); break;
            case CompiledConstantValue v: EmitStatement(v, il, ref successful); break;
            case CompiledBinaryOperatorCall v: EmitStatement(v, il, ref successful); break;
            case CompiledUnaryOperatorCall v: EmitStatement(v, il, ref successful); break;
            case CompiledVariableDefinition v: EmitStatement(v, il, ref successful); break;
            case CompiledVariableAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledParameterAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledFieldAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledDereference v: EmitStatement(v, il, ref successful); break;
            case CompiledFunctionCall v: EmitStatement(v, il, ref successful); break;
            case CompiledExternalFunctionCall v: EmitStatement(v, il, ref successful); break;
            case CompiledSetter v: EmitStatement(v, il, ref successful); break;
            case CompiledWhileLoop v: EmitStatement(v, il, ref successful); break;
            case CompiledBlock v: EmitStatement(v, il, ref successful); break;
            case CompiledForLoop v: EmitStatement(v, il, ref successful); break;
            case CompiledIf v: EmitStatement(v, il, ref successful); break;
            case CompiledBreak v: EmitStatement(v, il, ref successful); break;
            case CompiledContinue v: EmitStatement(v, il, ref successful); break;
            case CompiledGetReference v: EmitStatement(v, il, ref successful); break;
            case CompiledReinterpretation v: EmitStatement(v, il, ref successful); break;
            case CompiledCast v: EmitStatement(v, il, ref successful); break;
            case CompiledCrash v: EmitStatement(v, il, ref successful); break;
            case CompiledDummyExpression v: EmitStatement(v.Statement, il, ref successful); break;
            case CompiledSizeof v: EmitStatement(v, il, ref successful); break;
            case CompiledDelete v: EmitStatement(v, il, ref successful); break;
            case CompiledStackAllocation v: EmitStatement(v, il, ref successful); break;
            case CompiledConstructorCall v: EmitStatement(v, il, ref successful); break;
            case CompiledString v: EmitStatement(v, il, ref successful); break;
            case CompiledElementAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledFunctionReference v: EmitStatement(v, il, ref successful); break;
            case CompiledRuntimeCall v: EmitStatement(v, il, ref successful); break;
            case CompiledGoto v: EmitStatement(v, il, ref successful); break;
            case CompiledLabelDeclaration v: EmitStatement(v, il, ref successful); break;
            case CompiledRegisterAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledLabelReference v: EmitStatement(v, il, ref successful); break;
            case CompiledList v: EmitStatement(v, il, ref successful); break;
            case CompiledStackString v: EmitStatement(v, il, ref successful); break;
            case CompiledLambda v: EmitStatement(v, il, ref successful); break;
            case CompiledCompilerVariableAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledEnumMemberAccess v: EmitStatement(v, il, ref successful); break;
            case CompiledMeowExpression: break;
            case CompiledPack v: EmitStatement(v, il, ref successful); break;
            default: throw new UnreachableException(statement.GetType().Name);
        }
    }

    void EmitInlineArrayElementRef(CompiledExpression @base, CompiledExpression index, ILProxy il, ref bool successful)
    {
        if (!@base.Type.Is(out ArrayType? baseArrayType))
        {
            successful = false;
            return;
        }

        if (!ToType(baseArrayType, out _, out PossibleDiagnostic? typeError))
        {
            Diagnostics.Add(typeError.ToError(@base));
            successful = false;
            return;
        }

        EmitStatement(new CompiledGetReference()
        {
            Of = @base,
            Location = @base.Location,
            SaveValue = true,
            Type = new PointerType(@base.Type),
        }, il, ref successful);
        il.Emit(OpCodes.Conv_U);

        EmitStatement(index, il, ref successful);
        il.Emit(OpCodes.Conv_I);

        if (!FindSize(baseArrayType.Of, out int elementSize, out typeError))
        {
            Diagnostics.Add(typeError.ToError(@base));
            successful = false;
            return;
        }
        if (elementSize != 1)
        {
            EmitValue(elementSize, il);

            il.Emit(OpCodes.Mul);
            il.Emit(OpCodes.Add);
        }
        else
        {
            Diagnostics.Add(DiagnosticAt.OptimizationNotice($"Element size is 1 byte 😀", @base));
            il.Emit(OpCodes.Add);
        }
    }

    bool ToType(CompiledTypeExpression type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!CompileType(type, out GeneralType? w, out error))
        {
            result = null;
            return false;
        }

        return ToType(w, out result, out error);
    }
    bool ToType<T>(ImmutableArray<T> types, [NotNullWhen(true)] out Type[]? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
        where T : IHaveCompiledType
    {
        result = new Type[types.Length];
        error = null;

        for (int i = 0; i < types.Length; i++)
        {
            if (!ToType(types[i].Type, out result[i]!, out error)) return false;
        }

        return true;
    }
    bool ToType(GeneralType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error) => type switch
    {
        UnknownType v => ToType(v, out result, out error),
        AliasType v => ToType(v.Value, out result, out error),
        EnumType v => ToType(v.Definition.Type, out result, out error),
        VoidType v => ToType(v, out result, out error),
        AnyType v => ToType(v, out result, out error),
        PrimitiveType v => ToType(v, out result, out error),
        StructType v => ToType(v, out result, out error),
        PointerType v => ToType(v, out result, out error),
        ReferenceType v => ToType(v, out result, out error),
        ArrayType v => ToType(v, out result, out error),
        FunctionType v => ToType(v, out result, out error),
        TupleType v => ToType(v, out result, out error),
        _ => throw new UnreachableException(),
    };

    static bool ToType(UnknownType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        result = null;
        error = new PossibleDiagnostic($"Unknown type");
        return false;
    }

    bool ToType(PointerType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        if (false && type.To.Is(out ArrayType? arrayType) && ToType(arrayType.Of, out Type? arrayOf, out _))
        {
            result = arrayOf.MakeArrayType();
            return true;
        }
        else
        {
            result = typeof(nint);
            return true;
        }
    }
    bool ToType(ReferenceType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        if (false && type.To.Is(out ArrayType? arrayType) && ToType(arrayType.Of, out Type? arrayOf, out _))
        {
            result = arrayOf.MakeArrayType();
            return true;
        }
        else
        {
            result = typeof(nint);
            return true;
        }
    }
    static bool ToType(AnyType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        result = null;
        error = new PossibleDiagnostic($"Any type");
        return false;
    }
    static bool ToType(VoidType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        result = typeof(void);
        error = null;
        return true;
    }
    static bool ToType(PrimitiveType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        result = type.Type switch
        {
            PrimitiveTypeKind.U8 => typeof(byte),
            PrimitiveTypeKind.I8 => typeof(sbyte),
            PrimitiveTypeKind.U16 => typeof(ushort),
            PrimitiveTypeKind.I16 => typeof(short),
            PrimitiveTypeKind.U32 => typeof(uint),
            PrimitiveTypeKind.I32 => typeof(int),
            PrimitiveTypeKind.F32 => typeof(float),
            PrimitiveTypeKind.U64 => typeof(ulong),
            PrimitiveTypeKind.I64 => typeof(long),
            _ => throw new UnreachableException(),
        };
        return true;
    }
    static bool ToType(FunctionType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        result = typeof(nint);
        return true;
    }

    static bool ToType(TupleType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        result = null;
        throw new NotImplementedException();
    }

    static bool IsUnmanaged([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields)] Type t)
    {
        if (t.IsPrimitive || t.IsPointer || t.IsEnum) return true;
        if (t.IsGenericType || !t.IsValueType) return false;
        return t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .All(static x => IsUnmanaged(x.FieldType));
    }

    readonly List<(StructType Type, Type Value)> GeneratedStructTypes = new();
    readonly List<(ArrayType Type, Type Value)> GeneratedInlineArrayTypes = new();

    string GenerateTypeId(GeneralType type)
    {
        return MakeUnique(GenerateTypeId_(type));
    }

    string GenerateTypeId_(GeneralType type) => type.FinalValue switch
    {
        ArrayType v => MakeUnique($"{GenerateTypeId_(v.Of)}__{v.Length?.ToString() ?? ""}"),
        VoidType v => MakeUnique(v.ToString()),
        AnyType v => MakeUnique(v.ToString()),
        PrimitiveType v => MakeUnique(v.ToString()),
        FunctionType => MakeUnique("fnc"),
        PointerType => MakeUnique("ptr"),
        ReferenceType => MakeUnique("ref"),
        StructType v => MakeUnique(v.Struct.Identifier),
        TupleType => MakeUnique("tpl"),
        _ => throw new UnreachableException(),
    };

    string GenerateTypeId(StructType type) => MakeUnique(type.Struct.Identifier);

    string MakeUnique(string id) => Utils.MakeUnique(id, v => Module.GetType(v) is null);

    bool ToType(StructType type, [NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;

        result = GeneratedStructTypes.FirstOrDefault(v => v.Type.Equals(type) && Utils.SequenceEquals(v.Type.TemplateArguments, type.TemplateArguments, (a, b) => a.Equals(b))).Value;
        if (result is not null) return true;

        if (!type.AllGenericsDefined())
        {
            error = new PossibleDiagnostic($"Invalid template type", false);
            return false;
        }

        string id = GenerateTypeId(type);

        if (!FindSize(type, out int size, out error))
        {
            return false;
        }

        if (!GetFieldOffsets(type, out ImmutableDictionary<CompiledField, int>? fields, out error))
        {
            return false;
        }

        TypeBuilder builder = Module.DefineType(id, TypeAttributes.Public | TypeAttributes.ExplicitLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, typeof(ValueType), PackingSize.Size1, size);

        foreach ((CompiledField field, int offset) in fields)
        {
            GeneralType fieldType = type.ReplaceType(field.Type, out error);
            if (error is not null) return false;
            if (!ToType(fieldType, out Type? fieldType1, out error)) return false;

            FieldBuilder fieldBuilder = builder.DefineField(field.Identifier, fieldType1, FieldAttributes.Public);
            fieldBuilder.SetOffset(offset);
        }

        ConstructorBuilder constructor = builder.DefineConstructor(
            MethodAttributes.Public |
            MethodAttributes.SpecialName |
            MethodAttributes.RTSpecialName,
            CallingConventions.Standard,
            Array.Empty<Type>());
        ConstructorInfo conObj = typeof(object).GetConstructor(Array.Empty<Type>())!;

        ILProxy il = new(constructor.GetILGenerator(), Builders is not null);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, conObj);
        il.Emit(OpCodes.Ret);

        result = builder.CreateType();

        Builders?.Add(DebugTypeLayout(result, v =>
        {
            v.AppendLine();

            v.AppendLine($"  public {id}()");
            v.AppendLine($"  {{");
            v.AppendIndented("    ", il.ToString());
            v.AppendLine($"  }}");
        }));

        GeneratedStructTypes.Add((type, result));

        int managedSize = SizeOf(result);

        if (!base.FindSize(type, out int expectedSize, out PossibleDiagnostic? findSizeError))
        {
            error = new PossibleDiagnostic($"Couldn't check the generated struct's size.", findSizeError);
            return false;
        }

        if (managedSize != expectedSize)
        {
            error = new PossibleDiagnostic($"Generated struct `{result}` size ({managedSize}) doesn't match with the expected size ({expectedSize}).");
            return false;
        }

        return true;
    }
    bool ToType(ArrayType type, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields)][NotNullWhen(true)] out Type? result, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!type.TryGetLength(out int l))
        {
            error = new PossibleDiagnostic($"The array's length must be a constant", false);
            result = null;
            return false;
        }

        if (l <= 0)
        {
            error = new PossibleDiagnostic($"Invalid array length");
            result = null;
            return false;
        }

        error = null;

        result = GeneratedInlineArrayTypes.FirstOrDefault(v => v.Type.Equals(type)).Value;
        if (result is not null) return true;

        string id = GenerateTypeId(type);

        if (!FindSize(type.Of, out int elementSize, out error))
        {
            return false;
        }

        TypeBuilder builder = Module.DefineType(id, TypeAttributes.Public | TypeAttributes.SequentialLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, typeof(ValueType), PackingSize.Size1, elementSize * l);

        ConstructorBuilder constructor = builder.DefineConstructor(
            MethodAttributes.Public |
            MethodAttributes.SpecialName |
            MethodAttributes.RTSpecialName,
            CallingConventions.Standard,
            Array.Empty<Type>());
        ConstructorInfo conObj = typeof(object).GetConstructor(Array.Empty<Type>())!;

        ILProxy il = new(constructor.GetILGenerator(), Builders is not null);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, conObj);
        il.Emit(OpCodes.Ret);

        result = builder.CreateType();

        Builders?.Add(DebugTypeLayout(result, v =>
        {
            v.AppendLine();
            v.AppendLine($"  public {id}()");
            v.AppendLine($"  {{");
            v.AppendIndented("    ", il.ToString());
            v.AppendLine($"  }}");
        }));

        GeneratedInlineArrayTypes.Add((type, result));

        int size = SizeOf(result);

        if (!base.FindSize(type, out int expectedSize, out PossibleDiagnostic? findSizeError))
        {
            error = new PossibleDiagnostic($"Couldn't check the generated struct's size.", findSizeError);
            return false;
        }

        if (size != expectedSize)
        {
            error = new PossibleDiagnostic($"Generated struct `{result}` size ({size}) doesn't match with the expected size ({expectedSize}).");
            return false;
        }

        return true;
    }

    DynamicMethod GenerateCodeForTopLevelStatements(ImmutableArray<CompiledStatement> statements, ref bool successful)
    {
        DynamicMethod method = new(
            "top_level_statements",
            typeof(int),
            Array.Empty<Type>(),
            Module);
        ILProxy il = new(method.GetILGenerator(), Builders is not null);

        EmitFunctionBody(statements, il, ref successful);

        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ret);

        successful = successful && CheckCode(method);
        Builders?.Add(il.ToString());

        return method;
    }

    void EmitFunctionBody(ImmutableArray<CompiledStatement> statements, ILProxy il, ref bool successful)
    {
        ImmutableArray<KeyValuePair<CompiledVariableDefinition, LocalBuilder>> savedLocals = LocalBuilders.ToImmutableArray();
        ImmutableArray<Label> savedLoopLabels = LoopLabels.ToImmutableArray();

        LocalBuilders.Clear();
        LoopLabels.Clear();

        foreach (CompiledStatement statement in statements)
        {
            EmitStatement(statement, il, ref successful);
            if (statement is CompiledReturn) goto end;
        }

    end:

        LocalBuilders.Clear();
        LoopLabels.Clear();

        LocalBuilders.AddRange(savedLocals);
        LoopLabels.AddRange(savedLoopLabels);
    }

    readonly Stack<ICompiledFunctionDefinition> EmittingFunctionsStack = new();
    bool EmitFunction(ICompiledFunctionDefinition function, ImmutableDictionary<string, CompiledTemplateArgument>? templateArguments, [NotNullWhen(true)] out DynamicMethod? dynamicMethod)
    {
        dynamicMethod = null;

        // FIXME
        if (FunctionBuilders.TryGetValue(v => Utils.ReferenceEquals(v.Template, function) && StatementCompiler.TemplateArgumentsEquals(v.TemplateArguments, templateArguments), out dynamicMethod))
        {
            // Recursive call
            return true;
        }

        if (EmittingFunctionsStack.Any(v => Utils.ReferenceEquals(v, function)))
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Cannot start emitting function `{function.ToReadable()}` which is already in progress of emitting", function));
            return false;
        }

        using StackAuto<ICompiledFunctionDefinition> _ = EmittingFunctionsStack.PushAuto(function);
        if (EmittingFunctionsStack.Count > 10)
        {
            throw new StackOverflowException();
        }

        CompiledFunction? f = Functions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, function) && StatementCompiler.TemplateArgumentsEquals(v.TemplateArguments, templateArguments));
        if (f is null)
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Function `{function.ToReadable()}` not compiled", function));
            return false;
        }

        if (!EmitFunctionSignature(function, templateArguments, out dynamicMethod))
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Failed to emit function signature of `{function.ToReadable()}`", function));
            return false;
        }

        FunctionBuilders.Add((new TemplateInstance<ICompiledFunctionDefinition>(function, templateArguments), dynamicMethod));

        ImmutableArray<CompiledParameter> savedCompiledParameters = CompiledParameters.ToImmutableArray();
        CompiledParameters.Set(function.Parameters);

        ILProxy il = new(dynamicMethod.GetILGenerator(), Builders is not null);

        bool successful = true;
        EmitFunctionBody(f.Body.Statements, il, ref successful);

        GeneralType returnType = GeneralType.TryInsertTemplateParameters(function.Type, templateArguments);
        if (!returnType.SameAs(VoidType.Void) && !EmitDefaultValue(returnType, il, out PossibleDiagnostic? defaultValueError))
        {
            Diagnostics.Add(defaultValueError.ToError(f.Body.Location.After(), false));
            successful = false;
        }
        il.Emit(OpCodes.Ret);

        if (successful && !CheckCode(dynamicMethod))
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Invalid code emitted for function `{function.ToReadable()}`", f.Body));
            successful = false;
        }

        CompiledParameters.Set(savedCompiledParameters);

        if (!successful)
        {
            FunctionBuilders.Remove(v => StatementCompiler.TemplateArgumentsEquals(v.Function.TemplateArguments, templateArguments));
            return false;
        }

        if (Builders is not null)
        {
            StringBuilder stringBuilder = new();
            stringBuilder.AppendLine($"{dynamicMethod}");
            stringBuilder.AppendLine($"{{");
            stringBuilder.AppendIndented("  ", il.ToString());
            stringBuilder.AppendLine($"}}");
            Builders.Add(stringBuilder.ToString());
        }

        return true;
    }

    bool EmitFunctionSignature(ICompiledFunctionDefinition function, ImmutableDictionary<string, CompiledTemplateArgument>? templateArguments, [NotNullWhen(true)] out DynamicMethod? dynamicMethod)
    {
        dynamicMethod = null;
        if (!ToType(GeneralType.TryInsertTemplateParameters(function.Type, templateArguments), out Type? returnType, out PossibleDiagnostic? returnTypeError))
        {
            Diagnostics.Add(returnTypeError.ToError());
            return false;
        }
        Type[] parameterTypes = new Type[function.Parameters.Length];
        for (int i = 0; i < function.Parameters.Length; i++)
        {
            if (!ToType(GeneralType.TryInsertTemplateParameters(function.Parameters[i].Type, templateArguments), out parameterTypes[i]!, out PossibleDiagnostic? parameterTypesError))
            {
                Diagnostics.Add(parameterTypesError.ToError());
                return false;
            }
        }

        string identifier = function switch
        {
            CompiledFunctionDefinition v => v.Identifier,
            CompiledOperatorDefinition v => $"op_{v.Identifier switch
            {
                "+" => "add",
                "-" => "sub",
                "*" => "mul",
                "/" => "div",
                "%" => "mod",
                _ => v.Identifier,
            }}",
            CompiledGeneralFunctionDefinition v => $"genr_{v.Identifier}",
            _ => throw new UnreachableException(),
        };
        identifier = Utils.MakeUnique(identifier, v => !FunctionBuilders.Any(w => w.Builder.Name == v));

        dynamicMethod = new DynamicMethod(
            identifier,
            returnType,
            parameterTypes,
            Module
        );
        return true;
    }

    public static bool ScanForPointer(GeneralType type, Stack<GeneralType>? stack = null)
    {
        stack ??= new();
        if (stack.Any(v => v.Equals(type))) return true;
        using StackAuto<GeneralType> _ = stack.PushAuto(type);

        return type switch
        {
            UnknownType => false,
            AnyType => false,
            VoidType => false,
            PrimitiveType => false,
            PointerType => true,
            ReferenceType => true,
            AliasType v => ScanForPointer(v.Value),
            EnumType v => ScanForPointer(v.Definition.Type),
            StructType v => v.Struct.Fields.Any(field => ScanForPointer(GeneralType.TryInsertTemplateParameters(field.Type, v.TemplateArguments))),
            ArrayType v => ScanForPointer(v.Of),
            FunctionType => true,
            UnresolvedTemplateType => true,
            TupleType v => v.Items.Any(v => ScanForPointer(v)),
            _ => throw new UnreachableException(),
        };
    }

    static bool CheckMarshalSafety(GeneralType type, [NotNullWhen(false)] out PossibleDiagnostic? error, Stack<GeneralType>? stack = null)
    {
        error = null;

        stack ??= new();
        if (stack.Any(v => v.Equals(type))) return true;
        using StackAuto<GeneralType> _ = stack.PushAuto(type);

        if (type is UnresolvedTemplateType)
        {
            error = new PossibleDiagnostic($"Can't marshal a template type (like wtf bro what is this)");
            return false;
        }

        if (type is FunctionType)
        {
            error = new PossibleDiagnostic($"Can't marshal a function pointer");
            return false;
        }

        if (type switch
        {
            UnknownType => false,
            PrimitiveType => false,
            VoidType => false,
            AnyType => false,
            PointerType v => ScanForPointer(v.To), // Top-level pointers are okay
            ReferenceType v => ScanForPointer(v.To), // Top-level pointers are okay
            AliasType v => ScanForPointer(v.Value),
            EnumType v => ScanForPointer(v.Definition.Type),
            StructType v => v.Struct.Fields.Any(field => ScanForPointer(GeneralType.TryInsertTemplateParameters(field.Type, v.TemplateArguments))),
            ArrayType v => ScanForPointer(v.Of),
            TupleType v => v.Items.Any(v => ScanForPointer(v)),
            _ => throw new UnreachableException(),
        })
        {
            error = new PossibleDiagnostic($"Can't marshal nested pointers");
            return false;
        }

        return true;
    }

    public bool GenerateImplMarshaled(CompiledFunction function, [NotNullWhen(true)] out ExternalFunctionScopedSyncCallback? marshaled, out DynamicMethod? raw)
    {
        marshaled = null;
        raw = null;
        if (_marshalCache.TryGetValue(function, out marshaled)) return true;

        if (function.Function is IHaveAttributes attributes &&
            attributes.Attributes.Any(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier))
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{function.ToReadable()}` marked as MSIL incompatible", attributes.Attributes.First(v => v.Identifier.Content == AttributeConstants.MSILIncompatibleIdentifier), false));
            return false;
        }

        if (!function.Function.IsMsilCompatible)
        {
            Diagnostics.Add(DiagnosticAt.Error($"Function `{function.ToReadable()}` is not MSIL incompatible", function.Function, false));
            return false;
        }

        if (!EmitFunction(function.Function, function.TemplateArguments, out DynamicMethod? builder)) return false;
        if (!WrapWithMarshaling(builder, out DynamicMethod? marshaledBuilder)) return false;

        for (int i = 0; i < function.Function.Parameters.Length; i++)
        {
            if (!CheckMarshalSafety(function.Function.Parameters[i].Type, out PossibleDiagnostic? safetyError1))
            {
                Diagnostics.Add(safetyError1.ToWarning(function.Function.Definition.Parameters[i].Type));
                return false;
            }
        }
        if (!CheckMarshalSafety(function.Function.Type, out PossibleDiagnostic? safetyError2))
        {
            Diagnostics.Add(safetyError2.ToWarning(function.Function is FunctionDefinition v ? v.Type.Location : new Location(function.Function.Definition.Identifier.Position, function.Function.File)));
            return false;
        }

        GlobalContextType_Targets.SetValue(null, DelegateTargets.ToArray());

        marshaled = marshaledBuilder.CreateDelegate<ExternalFunctionScopedSyncCallback>();
        raw = builder;
        _marshalCache.Add(function, marshaled);

        return true;
    }

    static int GetManagedSize(Type type)
    {
        DynamicMethod method = new("GetManagedSizeImpl", typeof(uint), Array.Empty<Type>(), false);
        ILProxy gen = new(method.GetILGenerator(), false);
        gen.Emit(OpCodes.Sizeof, type);
        gen.Emit(OpCodes.Ret);
        Func<uint> func = method.CreateDelegate<Func<uint>>();
        return checked((int)func());
    }

    static string DebugTypeLayout([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields)] Type type, Action<StringBuilder>? additionalStuff = null)
    {
        object? value = Activator.CreateInstance(type);
        StringBuilder result = new();
        result.AppendLine($"{type} : {type.BaseType} {{");
        if (type.StructLayoutAttribute is not null)
        {
            result.AppendLine($"  CharSet: {type.StructLayoutAttribute.CharSet}");
            result.AppendLine($"  Pack: {type.StructLayoutAttribute.Pack}");
            result.AppendLine($"  Size: {GetManagedSize(type)} (defined as {type.StructLayoutAttribute.Size})");
            result.AppendLine($"  Layout: {type.StructLayoutAttribute.Value}");
            result.AppendLine($"");
        }
        else
        {
            result.AppendLine($"  Size: {GetManagedSize(type)}");
            result.AppendLine($"");
        }
        List<(FieldInfo, nint)> fieldAddresses = new();
        nint smallestAddress = default;
        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            DynamicMethod method = new("DebugTypeLayoutImpl", typeof(nint), new Type[] { typeof(object) }, false);
            ILProxy gen = new(method.GetILGenerator(), false);
            gen.Emit(OpCodes.Ldarg_0);
            gen.Emit(OpCodes.Ldflda, field);
            gen.Emit(OpCodes.Ret);
            nint address = value is null ? default : method.CreateDelegate<Func<object, nint>>().Invoke(value);
            fieldAddresses.Add((field, address));
            if (smallestAddress == default || smallestAddress > address)
            {
                smallestAddress = address;
            }
        }
        fieldAddresses.Sort(static (a, b) => (int)(a.Item2 - b.Item2));
        foreach ((FieldInfo field, nint address) in fieldAddresses)
        {
            result.Append("  ");
            if (value is not null)
            {
                result.Append($"{address - smallestAddress,-3}");
            }
            result.Append($"{field.FieldType} {field.Name}");
            result.AppendLine();
        }
        additionalStuff?.Invoke(result);
        result.AppendLine($"}}");
        return result.ToString();
    }

    readonly Dictionary<CompiledFunction, ExternalFunctionScopedSyncCallback> _marshalCache = new();

    static bool IsPointer(Type type) => type.IsPointer || type == typeof(nint) || type == typeof(nuint);

    enum MarshalDirection
    {
        VmToMsil,
        MsilToVm,
    }

    static Type MarshalType(Type type, MarshalDirection direction)
    {
        switch (direction)
        {
            case MarshalDirection.VmToMsil:
                if (IsPointer(type))
                {
                    return typeof(nint);
                }

                return type;
            case MarshalDirection.MsilToVm:
                if (IsPointer(type))
                {
                    return typeof(int);
                }

                return type;
            default:
                return type;
        }
    }

    static bool EmitValueMarshal(ILProxy il, Type type, MarshalDirection direction, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;

        if (direction == MarshalDirection.VmToMsil)
        {
            Type marshaledType = MarshalType(type, MarshalDirection.MsilToVm);
            if (!LoadIndirect(marshaledType, il, out error))
            {
                return false;
            }
        }

        if (IsPointer(type))
        {
            if (direction == MarshalDirection.VmToMsil)
            {
                il.Emit(OpCodes.Conv_I);
            }

            Label zeroLabel = il.DefineLabel();

            il.Emit(OpCodes.Dup);
            il.Emit(OpCodes.Brfalse_S, zeroLabel);

            il.Emit(OpCodes.Ldarg_0);
            il.Emit(direction switch
            {
                MarshalDirection.VmToMsil => OpCodes.Add,
                MarshalDirection.MsilToVm => OpCodes.Sub,
                _ => throw new UnreachableException(),
            });

            il.MarkLabel(zeroLabel);

            if (direction == MarshalDirection.MsilToVm)
            {
                il.Emit(OpCodes.Conv_I4);
            }
        }

        if (direction == MarshalDirection.MsilToVm)
        {
            Type marshaledType = MarshalType(type, MarshalDirection.MsilToVm);
            if (!StoreIndirect(marshaledType, il, out error))
            {
                return false;
            }
        }

        return true;
    }

    bool WrapWithMarshaling(DynamicMethod method, [NotNullWhen(true)] out DynamicMethod? marshaled)
    {
        marshaled = new(
            $"marshal___{method.Name}",
            typeof(void),
            new Type[] { typeof(nint), typeof(nint), typeof(nint) },
            Module);

        (Type Type, int Size)[] parameters =
            method.GetParameters()
            .Select(v => (v.ParameterType, MarshalType(v.ParameterType, MarshalDirection.MsilToVm)))
            .Select(v => (v.ParameterType, GetManagedSize(v.Item2)))
            .ToArray();
        int parametersSize = parameters.Sum(v => v.Size);

        ILProxy il = new(marshaled.GetILGenerator(), Builders is not null);
        if (method.ReturnType != typeof(void)) il.Emit(OpCodes.Ldarg_2);

        for (int i = 0; i < parameters.Length; i++)
        {
            (Type parameterType, int parameterSize) = parameters[i];

            parametersSize -= parameterSize;

            il.Emit(OpCodes.Ldarg_1);
            if (parametersSize > 0)
            {
                EmitValue(parametersSize, il);
                il.Emit(OpCodes.Conv_I);
                il.Emit(OpCodes.Add);
            }

            if (!EmitValueMarshal(il, parameterType, MarshalDirection.VmToMsil, out PossibleDiagnostic? error1))
            {
                Diagnostics.Add(error1.ToError());
                return false;
            }
        }

        il.Emit(OpCodes.Call, method);

        if (method.ReturnType != typeof(void))
        {
            if (!EmitValueMarshal(il, method.ReturnType, MarshalDirection.MsilToVm, out PossibleDiagnostic? error2))
            {
                Diagnostics.Add(error2.ToError());
                return false;
            }
        }

        il.Emit(OpCodes.Ret);

        if (Builders is not null)
        {
            StringBuilder stringBuilder = new();
            stringBuilder.AppendLine($"{marshaled}");
            stringBuilder.AppendLine($"{{");
            stringBuilder.AppendIndented("  ", il.ToString());
            stringBuilder.AppendLine($"}}");
            Builders.Add(stringBuilder.ToString());
        }

        if (!CheckCode(marshaled))
        {
            Diagnostics.Add(Diagnostic.Error("Failed to generate valid MSIL"));
            return false;
        }

        return true;
    }

    ILGeneratorResult GenerateImpl()
    {
        bool successful = true;

        DynamicMethod result = GenerateCodeForTopLevelStatements(TopLevelStatements, ref successful);

        if (!successful && !Diagnostics.HasErrors)
        {
            Diagnostics.Add(Diagnostic.Internal($"Failed to generate valid MSIL"));
        }

        GlobalContextType_Targets.SetValue(null, DelegateTargets.ToArray());

        return new ILGeneratorResult()
        {
            Module = Module,
            Methods = FunctionBuilders.Select(v => v.Builder).ToImmutableArray(),
            EntryPoint = result,
            EntryPointDelegate = result.CreateDelegate<Func<int>>(),
        };
    }

    public static ILGeneratorResult Generate(CompilerResult compilerResult, DiagnosticsCollection diagnostics, ILGeneratorSettings settings, ModuleBuilder? module = null)
        => new CodeGeneratorForIL(compilerResult, diagnostics, settings, module)
        .GenerateImpl();
}
