using System.IO;
using Vibrissa.Compiler;
using Vibrissa.Parsing.AST;

namespace Vibrissa.IR;

public sealed class IRResult
{
    public required IRBlock Root { get; init; }
    public required List<(TemplateInstance<ICompiledFunctionDefinition> Function, IRBlock Body)> Functions { get; init; }
}

public abstract class IRValue
{
    public readonly GeneralType Type;

    protected IRValue(GeneralType type) => Type = type;

    public abstract override string ToString();
}

public class IRTemporary : IRValue
{
    public readonly int Id;

    public IRTemporary(int id, GeneralType type) : base(type)
    {
        Id = id;
    }

    public override string ToString() => $"t{Id}";
}

public class IRFunctionRef : IRValue
{
    public readonly TemplateInstance<ICompiledFunctionDefinition> Function;

    public IRFunctionRef(TemplateInstance<ICompiledFunctionDefinition> function) : base(new FunctionType(GeneralType.TryInsertTemplateParameters(function.Template.Type, function.TemplateArguments), function.Template.Parameters.ToImmutableArray(v => GeneralType.TryInsertTemplateParameters(v.Type, function.TemplateArguments)), false))
    {
        Function = function;
    }

    public override string ToString() => Function.Template.ToReadable();
}

public class IRVoid : IRValue
{
    public IRVoid() : base(VoidType.Void)
    {
    }

    public override string ToString() => $"void";
}

public class IRConstant : IRValue
{
    public required CompiledValue Value;

    public IRConstant(GeneralType type) : base(type)
    {
    }

    public override string ToString() => Value.ToString();
}

public class IRBigConstant : IRValue
{
    public required ImmutableArray<CompiledValue> Values;

    public IRBigConstant(GeneralType type) : base(type)
    {
    }

    public override string ToString() => string.Join(' ', Values);
}

public class IRString : IRValue
{
    public required CompiledString Value;

    public IRString(GeneralType type) : base(type)
    {
    }

    public override string ToString() => Value.ToString();
}

public class IRPhi : IRValue
{
    public List<IRValue> Operands;
    public ImmutableArray<IRValue> Users;
    public IRBlock Block;

    public IRPhi(IRBlock block) : base(UnknownType.Instance)
    {
        Operands = new();
        Users = ImmutableArray<IRValue>.Empty;
        Block = block;
    }

    public void ReplaceBy(IRPhi same)
    {
        throw new NotImplementedException();
    }

    public override string ToString() => $"phi()";
}

public class IRCompilerVariable : IRValue
{
    public readonly string Identifier;

    public IRCompilerVariable(string identifier, GeneralType type) : base(type)
    {
        Identifier = identifier;
    }

    public override string ToString() => $"@{Identifier}";
}

public class IRParameter : IRValue
{
    public readonly CompiledParameter Parameter;

    public IRParameter(CompiledParameter parameter) : base(parameter.Type)
    {
        Parameter = parameter;
    }

    public override string ToString() => Parameter.Identifier;
}

public abstract class IRStatement
{
    public abstract override string ToString();
}

public abstract class IRAnyAssignment : IRStatement
{
    public required IRTemporary Target;
}

public enum IROperatorOp
{
    Add,
    Subtract,
    Divide,
    Multiply,
    Modulo,
    BitshiftLeft,
    BitshiftRight,
    BitwiseAnd,
    BitwiseOr,
    BitwiseXor,
    LogicAnd,
    LogicOr,
    CompareGT,
    CompareGEQ,
    CompareLT,
    CompareLEQ,
    CompareEQ,
    CompareNEQ,
}

public class IROperator : IRAnyAssignment
{
    public required IROperatorOp Operator;
    public required IRValue Left;
    public required IRValue Right;

    public override string ToString() => $"{Target} = {Left} {Operator switch
    {
        IROperatorOp.Add => "+",
        IROperatorOp.Subtract => "-",
        IROperatorOp.Divide => "/",
        IROperatorOp.Multiply => "*",
        IROperatorOp.Modulo => "%",
        IROperatorOp.BitshiftLeft => "<<",
        IROperatorOp.BitshiftRight => ">>",
        IROperatorOp.BitwiseAnd => "&",
        IROperatorOp.BitwiseOr => "|",
        IROperatorOp.BitwiseXor => "^",
        IROperatorOp.LogicAnd => "&&",
        IROperatorOp.LogicOr => "||",
        IROperatorOp.CompareGT => ">",
        IROperatorOp.CompareGEQ => ">=",
        IROperatorOp.CompareLT => "<",
        IROperatorOp.CompareLEQ => "</",
        IROperatorOp.CompareEQ => "==",
        IROperatorOp.CompareNEQ => "!=",
        _ => "?",
    }} {Right}";
}

public class IRAssignment : IRAnyAssignment
{
    public required IRValue Value;

    public override string ToString() => $"{Target} = {Value}";
}

public class IRFunctionCall : IRStatement
{
    public required IRTemporary? ReturnValue;
    public required ImmutableArray<IRValue> Arguments;
    public required IRValue Function;

    public override string ToString() => $"{(ReturnValue is null ? null : $"{ReturnValue} = ")}{Function}({string.Join(", ", Arguments)})";
}

public class IRExternalFunctionCall : IRStatement
{
    public required IRTemporary? ReturnValue;
    public required ImmutableArray<IRValue> Arguments;
    public required Runtime.Bytecode.IExternalFunction Function;

    public override string ToString() => $"{(ReturnValue is null ? null : $"{ReturnValue} = ")}{Function}({string.Join(", ", Arguments)})";
}

public class IRIndirectAssignment : IRStatement
{
    public required IRValue TargetAddress;
    public required IRValue Value;

    public override string ToString() => $"*({TargetAddress}) = {Value}";
}

public class IRCrash : IRStatement
{
    public required IRValue Value;

    public override string ToString() => $"{StatementKeywords.Crash} {Value}";
}

public class IRReturn : IRStatement
{
    public IRValue? Value;

    public override string ToString() => Value is null ? $"return" : $"return {Value}";
}

public abstract class IRBlock
{
    public int Id { get; }
    public ImmutableArray<IRStatement> Statements { get; set; }
    public List<IRBlock> Preds { get; }
    public abstract ImmutableArray<IRBlock> Nexts { get; }

    protected IRBlock(int id, ImmutableArray<IRStatement> statements)
    {
        Id = id;
        Preds = new();
        Statements = statements;
    }
}

public class IRSimpleBlock : IRBlock
{
    public IRBlock? Next { get; set; }
    public override ImmutableArray<IRBlock> Nexts => Next is null ? ImmutableArray<IRBlock>.Empty : ImmutableArray.Create(Next);

    public IRSimpleBlock(int id, ImmutableArray<IRStatement> statements) : base(id, statements)
    {
    }
}

public class IRBranch : IRBlock
{
    public required IRValue Condition { get; init; }
    public required IRBlock True { get; set; }
    public required IRBlock False { get; set; }

    public override ImmutableArray<IRBlock> Nexts => ImmutableArray.Create(True, False);

    public IRBranch(int id, ImmutableArray<IRStatement> statements) : base(id, statements)
    {
    }
}

public class IRLocalVersion
{
    public required IRTemporary Temporary;
    public required IRBlock? Block;
}

public class IRLocal
{
    public readonly List<IRLocalVersion> Values = new();
}

public class IRBuilder
{
    public IRBlock? PreviousBlock;
    public readonly List<IRStatement> Statements;
    public readonly List<IRTemporary> Temporaries;
    public readonly Dictionary<string, IRLocal> Locals;

    public readonly List<IRSimpleBlock> UnfinishedBlocks;
    public readonly List<IRLocalVersion> UnfinishedLocals;

    int BlockId;

    public IRBuilder()
    {
        PreviousBlock = null;
        Statements = new();
        Temporaries = new();
        Locals = new();

        UnfinishedBlocks = new();
        UnfinishedLocals = new();
    }

    public int NextBlockId() => ++BlockId;

    public void FinishLocals(IRBlock block)
    {
        foreach (IRAnyAssignment statement in block.Statements.OfType<IRAnyAssignment>())
        {
            for (int i = 0; i < UnfinishedLocals.Count; i++)
            {
                if (!Utils.ReferenceEquals(statement.Target, UnfinishedLocals[i].Temporary)) continue;
                UnfinishedLocals[i].Block = block;
                UnfinishedLocals.RemoveAt(i--);
            }
        }
    }

    public void FinishBlocks(IRBlock next)
    {
        foreach (IRSimpleBlock item in UnfinishedBlocks)
        {
            item.Next = next;
        }
        UnfinishedBlocks.Clear();
    }

    public ImmutableArray<IRStatement> CompileStatements()
    {
        ImmutableArray<IRStatement> result = Statements.ToImmutableArray();
        Statements.Clear();
        return result;
    }

    public IRTemporary NewTemporary(GeneralType type)
    {
        int id = 1;
        while (Temporaries.Any(v => v.Id == id))
        {
            id++;
        }
        IRTemporary result = new(id, type);
        Temporaries.Add(result);
        return result;
    }
}

public class IRGenerator
{
    readonly CompilerResult CompilerResult;
    readonly Dictionary<string, Dictionary<IRBlock, IRValue>> Variables = new();
    readonly HashSet<IRBlock> SealedBlocks = new();
    readonly Queue<TemplateInstance<ICompiledFunctionDefinition>> FunctionsQueue = new();
    readonly HashSet<TemplateInstance<ICompiledFunctionDefinition>> CompiledFunctions = new();

    void WriteVariable(string variable, IRBlock block, IRValue value)
    {
        (Variables[variable] ??= new())[block] = value;
    }

    IRValue ReadVariable(string variable, IRBlock block)
    {
        if (Variables[variable].TryGetValue(block, out IRValue? local))
        {
            return local;
        }
        else
        {
            return ReadVariableRecursive(variable, block);
        }
    }

    IRValue ReadVariableRecursive(string variable, IRBlock block)
    {
        IRValue val;
        if (!SealedBlocks.Contains(block))
        {
            val = new IRPhi(block);
        }
        else if (block.Preds.Count == 1)
        {
            val = ReadVariable(variable, block.Preds[0]);
        }
        else
        {
            IRPhi p = new(block);
            WriteVariable(variable, block, p);
            val = AddPhiOperands(variable, p);
        }
        WriteVariable(variable, block, val);
        return val;
    }

    IRValue AddPhiOperands(string variable, IRPhi phi)
    {
        foreach (IRBlock pred in phi.Block.Preds)
        {
            phi.Operands.Add(ReadVariable(variable, pred));
        }
        return TryRemoveTrivialPhi(phi);
    }

    IRValue TryRemoveTrivialPhi(IRPhi phi)
    {
        IRPhi? same = null;

        foreach (IRValue op in phi.Operands)
        {
            if (Utils.ReferenceEquals(op, same) || Utils.ReferenceEquals(op, phi))
            {
                continue;
            }

            if (same is not null)
            {
                return phi;
            }
        }

        if (same is null)
        {
            throw new NotImplementedException("The phi is unreachable or in the start block");
        }

        ImmutableArray<IRValue> users = phi.Users.Remove(phi);
        phi.ReplaceBy(same);

        foreach (IRValue use in users)
        {
            if (use is IRPhi usePhi)
            {
                TryRemoveTrivialPhi(usePhi);
            }
        }

        return same;
    }

    public IRGenerator(CompilerResult compilerResult)
    {
        CompilerResult = compilerResult;
    }

    IRValue EmitSizeof(CompiledTypeExpression expression, IRBuilder builder)
    {
        switch (expression)
        {
            case CompiledAliasTypeExpression v: return EmitSizeof(v.Value, builder);
            case CompiledArrayTypeExpression v:
            {
                IRTemporary res = builder.NewTemporary(PrimitiveType.I32);
                IRValue a = EmitSizeof(v.Of, builder);
                builder.Statements.Add(new IRAssignment()
                {
                    Target = res,
                    Value = a,
                });
                if (v.Length is null) throw new NotImplementedException();
                IRValue b = EmitExpression(v.Length, builder);
                IRTemporary res1 = builder.NewTemporary(PrimitiveType.I32);
                builder.Statements.Add(new IROperator()
                {
                    Target = res1,
                    Left = res,
                    Right = b,
                    Operator = IROperatorOp.Multiply,
                });
                return res1;
            }
            case CompiledPrimitiveTypeExpression v:
                return v.RuntimeType switch
                {
                    RuntimeType.Null => new IRConstant(PrimitiveType.I32) { Value = 0 },
                    RuntimeType.U8 => new IRConstant(PrimitiveType.I32) { Value = 1 },
                    RuntimeType.I8 => new IRConstant(PrimitiveType.I32) { Value = 1 },
                    RuntimeType.U16 => new IRConstant(PrimitiveType.I32) { Value = 2 },
                    RuntimeType.I16 => new IRConstant(PrimitiveType.I32) { Value = 2 },
                    RuntimeType.U32 => new IRConstant(PrimitiveType.I32) { Value = 4 },
                    RuntimeType.I32 => new IRConstant(PrimitiveType.I32) { Value = 4 },
                    RuntimeType.F32 => new IRConstant(PrimitiveType.I32) { Value = 4 },
                    _ => throw new UnreachableException(),
                };
            case CompiledEnumTypeExpression: throw new NotImplementedException();
            case CompiledFunctionTypeExpression: return new IRConstant(PrimitiveType.I32) { Value = 4 };
            case CompiledUnresolvedTemplateTypeExpression: throw new UnreachableException();
            case CompiledPointerTypeExpression: return new IRConstant(PrimitiveType.I32) { Value = 4 };
            case CompiledReferenceTypeExpression: return new IRConstant(PrimitiveType.I32) { Value = 4 };
            case CompiledStructTypeExpression:
            {
                throw new NotImplementedException();
                //IRTemporary res = builder.NewTemporary(BuiltinType.I32);
                //builder.Statements.Add(new IRAssignment()
                //{
                //    Target = res,
                //    Value = new IRConstant(BuiltinType.I32) { Value = 0 },
                //});
                //foreach (CompiledField field in v.Struct.Fields)
                //{
                //    IRValue s = EmitSizeof(GeneralType.TryInsertTemplateParameters(field.Type, v.TemplateArguments));
                //    IRTemporary res1 = builder.NewTemporary(BuiltinType.I32);
                //    builder.Statements.Add(new IROperator()
                //    {
                //        Target = res1,
                //        Left = res,
                //        Right = s,
                //        Operator = IROperatorOp.Add,
                //    });
                //    res = res1;
                //}
                //return res;
            }
            default: throw new UnreachableException();
        }
    }
    IRValue EmitExpression(CompiledSizeof expression, IRBuilder builder)
    {
        return EmitSizeof(expression.Of, builder);
    }
    IRValue EmitExpression(CompiledBinaryOperatorCall expression, IRBuilder builder)
    {
        IRValue left = EmitExpression(expression.Left, builder);
        IRValue right = EmitExpression(expression.Right, builder);

        IROperatorOp op = expression.Operator switch
        {
            "+" => IROperatorOp.Add,
            "-" => IROperatorOp.Subtract,
            "/" => IROperatorOp.Divide,
            "*" => IROperatorOp.Multiply,
            "%" => IROperatorOp.Modulo,
            "<<" => IROperatorOp.BitshiftLeft,
            ">>" => IROperatorOp.BitshiftRight,
            "&" => IROperatorOp.BitwiseAnd,
            "|" => IROperatorOp.BitwiseOr,
            "^" => IROperatorOp.BitwiseXor,
            "&&" => IROperatorOp.LogicAnd,
            "||" => IROperatorOp.LogicOr,
            ">" => IROperatorOp.CompareGT,
            ">=" => IROperatorOp.CompareGEQ,
            "<" => IROperatorOp.CompareLT,
            "<=" => IROperatorOp.CompareLEQ,
            "==" => IROperatorOp.CompareEQ,
            "!=" => IROperatorOp.CompareNEQ,
            _ => throw new UnreachableException(expression.Operator),
        };

        IRTemporary target = builder.NewTemporary(expression.Type);
        builder.Statements.Add(new IROperator()
        {
            Target = target,
            Left = left,
            Right = right,
            Operator = op,
        });
        return target;
    }
    IRValue EmitExpression(CompiledUnaryOperatorCall expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledConstantValue expression, IRBuilder _)
    {
        return new IRConstant(expression.Type)
        {
            Value = expression.Value,
        };
    }
    IRValue EmitExpression(CompiledRegisterAccess expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledVariableAccess expression, IRBuilder builder)
    {
        IRLocal local = builder.Locals[expression.Variable.Identifier];
        if (local.Values.Count == 0)
        {
            throw new NotImplementedException();
        }
        else if (local.Values.Count == 1)
        {
            return local.Values[0].Temporary;
        }
        else
        {
            IRTemporary temp = builder.NewTemporary(expression.Type);
            bool ok = false;
            foreach (IRLocalVersion item in local.Values)
            {
                if (item.Block is null) continue;
                if (!builder.UnfinishedBlocks.Contains(item.Block)) continue;
                item.Block.Statements = item.Block.Statements.Add(new IRAssignment()
                {
                    Target = temp,
                    Value = item.Temporary,
                });
                //if (ok) throw new NotImplementedException();
                ok = true;
            }
            if (!ok) throw new NotImplementedException();
            return temp;
        }
    }
    IRValue EmitExpression(CompiledExpressionVariableAccess expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledParameterAccess expression, IRBuilder builder)
    {
        return new IRParameter(expression.Parameter);
    }
    IRValue EmitExpression(CompiledFunctionReference expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledLabelReference expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledFieldAccess expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledElementAccess expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledGetReference expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledDereference expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledStackAllocation expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledConstructorCall expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledCast expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledReinterpretation expression, IRBuilder builder) => EmitExpression(expression.Value, builder) switch
    {
        IRTemporary v => new IRTemporary(v.Id, expression.Type),
        IRConstant v => new IRConstant(expression.Type) { Value = v.Value },
        IRVoid => new IRVoid(),
        IRCompilerVariable v => new IRCompilerVariable(v.Identifier, expression.Type),
        _ => throw new UnreachableException(),
    };
    IRValue EmitExpression(CompiledRuntimeCall expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledFunctionCall expression, IRBuilder builder)
    {
        List<IRValue> arguments = new();
        foreach (CompiledArgument item in expression.Arguments)
        {
            arguments.Add(EmitExpression(item, builder));
        }
        IRTemporary? returnValue = null;
        if (expression.SaveValue && expression.Function.Template.ReturnSomething)
        {
            returnValue = builder.NewTemporary(GeneralType.TryInsertTemplateParameters(expression.Function.Template.Type, expression.Function.TemplateArguments));
        }
        builder.Statements.Add(new IRFunctionCall()
        {
            Function = new IRFunctionRef(expression.Function),
            Arguments = arguments.ToImmutableArray(),
            ReturnValue = returnValue,
        });
        FunctionsQueue.Enqueue(expression.Function);
        return returnValue as IRValue ?? new IRVoid();
    }
    void EmitDeallocator(IRTemporary value, CompiledCleanup cleanup, IRBuilder builder)
    {
        if (cleanup.Deallocator is null)
        {
            return;
        }

        if (cleanup.Deallocator.Template.ExternalFunctionName is not null)
        {
            throw new NotImplementedException();
        }

        if (cleanup.Deallocator.Template.ReturnSomething)
        { throw new NotImplementedException(); }

        throw new NotImplementedException();

        /*
        AddComment(" .:");

        InstructionLabel label = LabelForDefinition(cleanup.Deallocator);
        Call(label, f.Flags.HasFlag(FunctionFlags.CapturesGlobalVariables));

        if (!label.IsMarked)
        { UndefinedFunctionOffsets.Add(new UndefinedOffset(cleanup.Location, cleanup.Deallocator.UnsafeTo<IHaveInstructionOffset>())); }

        if (cleanup.Deallocator.Template.ReturnSomething)
        {
            AddComment($" Clear return value:");

            // todo: wtf?
            const int returnValueSize = 0;
            Pop(returnValueSize);
        }

        AddComment("}");
        */
    }
    /*
    void EmitDestructor(CompiledCleanup cleanup)
    {
        if (StatementCompiler.AllowDeallocate(cleanup.TrashType))
        {
            if (cleanup.Destructor is null)
            {
                AddComment($"Pointer value should be already there");
                GenerateDeallocator(cleanup);

                return;
            }
        }
        else
        {
            if (cleanup.Destructor is null)
            {
                return;
            }
        }

        CompiledFunction? f = Functions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, cleanup.Destructor.Template) && StatementCompiler.TemplateArgumentsEquals(v.TemplateArguments, cleanup.Destructor.TemplateArguments));
        if (f is null)
        {
            Diagnostics.Add(DiagnosticAt.Internal($"Function `{cleanup.Destructor.Template.ToReadable()}` wasn't compiled", cleanup));
            return;
        }

        AddComment(" Param0 should be already there");

        AddComment(" .:");

        InstructionLabel label = LabelForDefinition(cleanup.Destructor);
        Call(label, f.Flags.HasFlag(FunctionFlags.CapturesGlobalVariables));

        if (!label.IsMarked)
        { UndefinedFunctionOffsets.Add(new UndefinedOffset(cleanup.Location, cleanup.Destructor.UnsafeTo<IHaveInstructionOffset>())); }

        if (StatementCompiler.AllowDeallocate(cleanup.TrashType))
        {
            GenerateDeallocator(cleanup);
        }

        AddComment("}");
    }
    */
    IRValue EmitExpression(CompiledExternalFunctionCall expression, IRBuilder builder)
    {
        List<IRValue> arguments = new();
        foreach (CompiledArgument item in expression.Arguments)
        {
            arguments.Add(EmitExpression(item, builder));
        }
        IRTemporary? returnValue = null;
        if (expression.SaveValue && expression.Function.ReturnValueSize > 0)
        {
            returnValue = builder.NewTemporary(expression.Type);
        }
        builder.Statements.Add(new IRExternalFunctionCall()
        {
            Function = expression.Function,
            Arguments = arguments.ToImmutableArray(),
            ReturnValue = returnValue,
        });
        for (int i = 0; i < expression.Arguments.Length; i++)
        {
            if (expression.Arguments[i].Cleanup is not null)
            {
                throw new NotImplementedException();
            }
        }
        return returnValue as IRValue ?? new IRVoid();
    }
    IRValue EmitExpression(CompiledDummyExpression expression, IRBuilder builder)
    {
        EmitStatement(expression.Statement, builder);
        return new IRVoid();
    }
    IRValue EmitExpression(CompiledString expression, IRBuilder builder)
    {
        return new IRString(expression.Type)
        {
            Value = expression
        };
    }
    IRValue EmitExpression(CompiledStackString expression, IRBuilder builder)
    {
        CompiledValue[] res = new CompiledValue[expression.Value.Length + (expression.IsNullTerminated ? 1 : 0)];
        for (int i = 0; i < expression.Value.Length; i++)
        {
            res[i] = expression.IsUTF8 ? CompiledValue.CreateUnsafe(expression.Value[i], RuntimeType.U8) : CompiledValue.CreateUnsafe(expression.Value[i], RuntimeType.U16);
        }
        if (expression.IsNullTerminated) res[^1] = expression.IsUTF8 ? CompiledValue.CreateUnsafe(0, RuntimeType.U8) : CompiledValue.CreateUnsafe(0, RuntimeType.U16);
        return new IRBigConstant(expression.Type)
        {
            Values = res.ToImmutableArray(),
        };
    }
    IRValue EmitExpression(CompiledLambda expression, IRBuilder builder) { throw new NotImplementedException(); }
    IRValue EmitExpression(CompiledCompilerVariableAccess expression, IRBuilder builder)
    {
        return new IRCompilerVariable(expression.Identifier, expression.Type);
    }
    IRValue EmitExpression(CompiledArgument expression, IRBuilder builder)
    {
        return EmitExpression(expression.Value, builder);
    }
    IRValue EmitExpression(CompiledExpression expression, IRBuilder builder) => expression switch
    {
        CompiledSizeof v => EmitExpression(v, builder),
        CompiledBinaryOperatorCall v => EmitExpression(v, builder),
        CompiledUnaryOperatorCall v => EmitExpression(v, builder),
        CompiledConstantValue v => EmitExpression(v, builder),
        CompiledRegisterAccess v => EmitExpression(v, builder),
        CompiledVariableAccess v => EmitExpression(v, builder),
        CompiledExpressionVariableAccess v => EmitExpression(v, builder),
        CompiledParameterAccess v => EmitExpression(v, builder),
        CompiledFunctionReference v => EmitExpression(v, builder),
        CompiledLabelReference v => EmitExpression(v, builder),
        CompiledFieldAccess v => EmitExpression(v, builder),
        CompiledElementAccess v => EmitExpression(v, builder),
        CompiledGetReference v => EmitExpression(v, builder),
        CompiledDereference v => EmitExpression(v, builder),
        CompiledStackAllocation v => EmitExpression(v, builder),
        CompiledConstructorCall v => EmitExpression(v, builder),
        CompiledCast v => EmitExpression(v, builder),
        CompiledReinterpretation v => EmitExpression(v, builder),
        CompiledRuntimeCall v => EmitExpression(v, builder),
        CompiledFunctionCall v => EmitExpression(v, builder),
        CompiledExternalFunctionCall v => EmitExpression(v, builder),
        CompiledDummyExpression v => EmitExpression(v, builder),
        CompiledString v => EmitExpression(v, builder),
        CompiledStackString v => EmitExpression(v, builder),
        CompiledLambda v => EmitExpression(v, builder),
        CompiledCompilerVariableAccess v => EmitExpression(v, builder),
        CompiledArgument v => EmitExpression(v, builder),
        _ => throw new NotImplementedException($"Unimplemented expression `{expression.GetType().Name}`"),
    };

    void EmitStatement(CompiledVariableDefinition statement, IRBuilder builder)
    {
        if (statement.InitialValue is not null)
        {
            EmitStatement(new CompiledSetter()
            {
                Target = new CompiledVariableAccess()
                {
                    Variable = statement,
                    Type = statement.Type,
                    Location = statement.Location,
                    SaveValue = true,
                },
                Value = statement.InitialValue,
                IsCompoundAssignment = false,
                Location = statement.Location,
            }, builder);
        }
    }
    void EmitStatement(CompiledReturn statement, IRBuilder builder)
    {
        if (statement.Value is not null)
        {
            IRValue v = EmitExpression(statement.Value, builder);
            builder.Statements.Add(new IRReturn()
            {
                Value = v,
            });
        }
        else
        {
            builder.Statements.Add(new IRReturn());
        }
    }
    void EmitStatement(CompiledCrash statement, IRBuilder builder)
    {
        IRValue value = EmitExpression(statement.Value, builder);
        builder.Statements.Add(new IRCrash()
        {
            Value = value,
        });
    }
    void EmitStatement(CompiledBreak statement, IRBuilder builder) { throw new NotImplementedException(); }
    void EmitStatement(CompiledDelete statement, IRBuilder builder) { throw new NotImplementedException(); }
    void EmitStatement(CompiledGoto statement, IRBuilder builder) { throw new NotImplementedException(); }
    void EmitStatement(CompiledSetter statement, IRBuilder builder)
    {
        switch (statement.Target)
        {
            case CompiledVariableAccess v:
            {
                IRValue value = EmitExpression(statement.Value, builder);

                IRTemporary target = builder.NewTemporary(value.Type);
                if (!builder.Locals.TryGetValue(v.Variable.Identifier, out IRLocal? local))
                {
                    local = builder.Locals[v.Variable.Identifier] = new IRLocal();
                }

                IRLocalVersion newVersion = new()
                {
                    Temporary = target,
                    Block = null,
                };
                builder.UnfinishedLocals.Add(newVersion);
                local.Values.Add(newVersion);

                builder.Statements.Add(new IRAssignment()
                {
                    Target = target,
                    Value = value,
                });
                break;
            }
            case CompiledDereference v:
            {
                IRValue target = EmitExpression(v.Address, builder);
                IRValue value = EmitExpression(statement.Value, builder);

                builder.Statements.Add(new IRIndirectAssignment()
                {
                    TargetAddress = target,
                    Value = value,
                });
                break;
            }
            default:
                throw new UnreachableException(statement.Target.GetType().Name);
        }
    }
    void EmitStatement(CompiledWhileLoop statement, IRBuilder builder)
    {
        IRValue condition = EmitExpression(statement.Condition, builder);

        ImmutableArray<IRStatement> previousStatements = builder.CompileStatements();

        EmitStatement(statement.Body, builder);
        IRSimpleBlock trueBranch = new(builder.NextBlockId(), builder.CompileStatements());
        builder.FinishLocals(trueBranch);

        IRSimpleBlock falseBranch = new(builder.NextBlockId(), ImmutableArray<IRStatement>.Empty);

        IRBranch block = new(builder.NextBlockId(), previousStatements)
        {
            Condition = condition,
            True = trueBranch,
            False = falseBranch,
        };
        builder.FinishLocals(block);
        builder.FinishBlocks(block);

        trueBranch.Next = block;

        builder.UnfinishedBlocks.Add(falseBranch);
    }
    void EmitStatement(CompiledForLoop statement, IRBuilder builder) { throw new NotImplementedException(); }
    void EmitStatement(CompiledIf statement, IRBuilder builder)
    {
        IRValue condition = EmitExpression(statement.Condition, builder);

        ImmutableArray<IRStatement> previousStatements = builder.CompileStatements();

        EmitStatement(statement.Body, builder);
        IRSimpleBlock trueBranch = new(builder.NextBlockId(), builder.CompileStatements());
        builder.FinishLocals(trueBranch);

        IRSimpleBlock falseBranch;

        if (statement.Next is not null)
        {
            switch (statement.Next)
            {
                case CompiledIf v: EmitStatement(v, builder); break;
                case CompiledElse v: EmitStatement(v.Body, builder); break;
                default: throw new UnreachableException();
            }
            falseBranch = new IRSimpleBlock(builder.NextBlockId(), builder.CompileStatements());
            builder.FinishLocals(falseBranch);
        }
        else
        {
            falseBranch = new(builder.NextBlockId(), ImmutableArray<IRStatement>.Empty);
        }

        IRBranch block = new(builder.NextBlockId(), previousStatements)
        {
            Condition = condition,
            True = trueBranch,
            False = falseBranch,
        };
        builder.FinishLocals(block);
        builder.FinishBlocks(block);

        builder.UnfinishedBlocks.Add(trueBranch);
        builder.UnfinishedBlocks.Add(falseBranch);

    }
    void EmitStatement(CompiledBlock statement, IRBuilder builder)
    {
        foreach (CompiledStatement item in statement.Statements)
        {
            EmitStatement(item, builder);
        }
    }
    void EmitStatement(CompiledLabelDeclaration statement, IRBuilder builder) { throw new NotImplementedException(); }
    void EmitStatement(CompiledStatement statement, IRBuilder builder)
    {
        switch (statement)
        {
            case CompiledExpression v: EmitExpression(v, builder); break;
            case CompiledVariableDefinition v: EmitStatement(v, builder); break;
            case CompiledReturn v: EmitStatement(v, builder); break;
            case CompiledCrash v: EmitStatement(v, builder); break;
            case CompiledBreak v: EmitStatement(v, builder); break;
            case CompiledDelete v: EmitStatement(v, builder); break;
            case CompiledGoto v: EmitStatement(v, builder); break;
            case CompiledSetter v: EmitStatement(v, builder); break;
            case CompiledWhileLoop v: EmitStatement(v, builder); break;
            case CompiledForLoop v: EmitStatement(v, builder); break;
            case CompiledIf v: EmitStatement(v, builder); break;
            case CompiledBlock v: EmitStatement(v, builder); break;
            case CompiledLabelDeclaration v: EmitStatement(v, builder); break;
            case CompiledEmptyStatement: break;
            default: throw new UnreachableException(statement.GetType().Name);
        }
    }

    IRBlock EmitFullBlock(ImmutableArray<CompiledStatement> statements)
    {
        IRBuilder builder = new();
        IRSimpleBlock root = new(builder.NextBlockId(), ImmutableArray<IRStatement>.Empty);
        builder.UnfinishedBlocks.Add(root);

        foreach (CompiledStatement statement in statements)
        {
            EmitStatement(statement, builder);
        }

        IRSimpleBlock end = new(builder.NextBlockId(), builder.CompileStatements());
        builder.FinishLocals(end);
        builder.FinishBlocks(end);

        return Collapse(root);
    }

    static IRBlock Collapse(IRBlock root)
    {
        HashSet<IRBlock> allBlocks = new();
        Queue<IRBlock> r = new();
        r.Enqueue(root);
        while (r.TryDequeue(out IRBlock? b))
        {
            if (!allBlocks.Add(b)) continue;
            switch (b)
            {
                case IRSimpleBlock simpleBlock:
                    if (simpleBlock.Next is not null) r.Enqueue(simpleBlock.Next);
                    break;
                case IRBranch branch:
                    if (branch.True is not null) r.Enqueue(branch.True);
                    if (branch.False is not null) r.Enqueue(branch.False);
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        foreach (IRBlock block in allBlocks)
        {
            if (block.Statements.Length > 0) continue;

            IRBlock? endShortcut = null;
            switch (block)
            {
                case IRSimpleBlock simpleBlock:
                    if (simpleBlock.Next is null) break;
                    endShortcut = simpleBlock.Next;
                    break;
                case IRBranch branch:
                    if (branch.Condition is IRConstant constant)
                    {
                        if (constant.Value)
                        {
                            endShortcut = branch.True;
                        }
                        else
                        {
                            endShortcut = branch.False;
                        }
                    }
                    break;
                default:
                    throw new UnreachableException();
            }

            if (endShortcut is null) continue;

            if (root == block) root = endShortcut;
            foreach (IRBlock other in allBlocks)
            {
                switch (other)
                {
                    case IRSimpleBlock otherSimpleBlock:
                        if (otherSimpleBlock.Next == block) otherSimpleBlock.Next = endShortcut;
                        break;
                    case IRBranch otherBranch:
                        if (otherBranch.True == block) otherBranch.True = endShortcut;
                        if (otherBranch.False == block) otherBranch.False = endShortcut;
                        break;
                    default:
                        throw new UnreachableException();
                }
            }
        }

        return root;
    }

    IRResult Generate()
    {
        IRBlock root = EmitFullBlock(CompilerResult.Statements);

        List<(TemplateInstance<ICompiledFunctionDefinition> Function, IRBlock Body)> fs = new();
        while (FunctionsQueue.TryDequeue(out TemplateInstance<ICompiledFunctionDefinition>? f))
        {
            if (CompiledFunctions.Contains(f)) continue;
            CompiledFunctions.Add(f);

            CompiledFunction? w = CompilerResult.Functions.FirstOrDefault(v => Utils.ReferenceEquals(v.Function, f.Template) && StatementCompiler.TemplateArgumentsEquals(v.TemplateArguments, f.TemplateArguments));
            if (w is null) continue;

            IRBlock block = EmitFullBlock(w.Body.Statements);
            fs.Add((f, block));
        }

        return new()
        {
            Root = root,
            Functions = fs,
        };
    }

    static void Dump(IRBlock? block, HashSet<int> printedBlocks, TextWriter writer)
    {
        switch (block)
        {
            case IRSimpleBlock v: Dump(v, printedBlocks, writer); break;
            case IRBranch v: Dump(v, printedBlocks, writer); break;
            default: break;
        }
    }

    static void Dump(IRBranch branch, HashSet<int> printedBlocks, TextWriter writer)
    {
        if (!printedBlocks.Add(branch.Id)) return;

        writer.WriteLine();
        writer.WriteLine($"{branch.Id}:");

        foreach (IRStatement item in branch.Statements)
        {
            writer.WriteLine(item.ToString());
        }

        writer.WriteLine($"if {branch.Condition} -> {branch.True.Id}");
        writer.WriteLine($"else -> {branch.False.Id}");

        Dump(branch.True, printedBlocks, writer);
        Dump(branch.False, printedBlocks, writer);
    }

    static void Dump(IRSimpleBlock block, HashSet<int> printedBlocks, TextWriter writer)
    {
        if (!printedBlocks.Add(block.Id)) return;

        writer.WriteLine();
        writer.WriteLine($"{block.Id}:");

        foreach (IRStatement item in block.Statements)
        {
            writer.WriteLine(item.ToString());
        }

        writer.WriteLine($"-> {block.Next?.Id.ToString() ?? "null"}");

        Dump(block.Next, printedBlocks, writer);
    }

    public static void Dump(IRSimpleBlock root, TextWriter writer) => Dump(root, new(), writer);

    public static void Dump(IRResult result, TextWriter writer)
    {
        foreach ((TemplateInstance<ICompiledFunctionDefinition> function, IRBlock block) in result.Functions)
        {
            writer.WriteLine(function.Template.ToReadable());
            writer.WriteLine('{');
            Dump(block, new(), writer);
            writer.WriteLine('}');
            writer.WriteLine();
        }
        Dump(result.Root, new(), writer);
    }

    public static IRResult Generate(CompilerResult compilerResult) => new IRGenerator(compilerResult).Generate();
}
