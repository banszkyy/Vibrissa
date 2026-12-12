using Vibrissa.Compiler;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Runtime.Debug;

namespace Vibrissa.Generators;

public abstract class CodeGenerator
{
    public readonly struct ControlFlowBlock
    {
        public int? FlagAddress { get; }
        public Stack<int> PendingJumps { get; }
        public Stack<bool> Doings { get; }
        public ILocated Location { get; }

        public ControlFlowBlock(int? flagAddress, ILocated location)
        {
            FlagAddress = flagAddress;
            PendingJumps = new Stack<int>();
            Doings = new Stack<bool>();

            PendingJumps.Push(0);
            Doings.Push(false);
            Location = location;
        }
    }

    #region Protected Fields

    protected readonly Stack<CompiledParameter> CompiledParameters;
    protected readonly Stack<CompiledVariableDefinition> CompiledLocalVariables;
    protected readonly Stack<CompiledVariableDefinition> CompiledGlobalVariables;
    protected readonly Stack<CompiledLabelDeclaration> CompiledInstructionLabels;

    protected bool InFunction;
    protected readonly Dictionary<string, CompiledTemplateArgument> TemplateArguments;
    protected DebugInformation? DebugInfo;
    protected abstract RuntimeInfo RuntimeInfo { get; }

    internal readonly DiagnosticsCollection Diagnostics;

    public readonly ImmutableArray<CompiledStatement> TopLevelStatements;
    public readonly ImmutableArray<CompiledFunction> Functions;

    #endregion

    protected CodeGenerator(CompilerResult compilerResult, DiagnosticsCollection diagnostics)
    {
        Functions = compilerResult.Functions;
        TopLevelStatements = compilerResult.Statements;

        CompiledParameters = new Stack<CompiledParameter>();
        CompiledLocalVariables = new Stack<CompiledVariableDefinition>();
        CompiledGlobalVariables = new Stack<CompiledVariableDefinition>();
        CompiledInstructionLabels = new Stack<CompiledLabelDeclaration>();

        InFunction = false;
        TemplateArguments = new Dictionary<string, CompiledTemplateArgument>();

        Diagnostics = diagnostics;
    }

    #region SetTemplateArguments()

    protected void SetTemplateArguments(ImmutableDictionary<string, CompiledTemplateArgument>? arguments)
    {
        TemplateArguments.Clear();
        if (arguments is not null) TemplateArguments.AddRange(arguments);
    }

    protected void SetTemplateArguments(ImmutableDictionary<string, CompiledTemplateArgument>? arguments, out Dictionary<string, CompiledTemplateArgument> old)
    {
        old = new Dictionary<string, CompiledTemplateArgument>(TemplateArguments);
        TemplateArguments.Clear();
        if (arguments is not null) TemplateArguments.AddRange(arguments);
    }

    protected TemplateArgumentsScope SetTemplateArgumentsScope(ImmutableDictionary<string, CompiledTemplateArgument>? arguments)
    {
        TemplateArgumentsScope scope = new(this, TemplateArguments);
        TemplateArguments.Clear();
        if (arguments is not null) TemplateArguments.AddRange(arguments);
        return scope;
    }

    protected readonly struct TemplateArgumentsScope : IDisposable
    {
        readonly CodeGenerator _codeGenerator;
        readonly ImmutableDictionary<string, CompiledTemplateArgument> _prev;

        public TemplateArgumentsScope(CodeGenerator codeGenerator, IDictionary<string, CompiledTemplateArgument>? prev)
        {
            _codeGenerator = codeGenerator;
            _prev = prev?.ToImmutableDictionary() ?? ImmutableDictionary<string, CompiledTemplateArgument>.Empty;
        }

        public void Dispose() => _codeGenerator.SetTemplateArguments(_prev);
    }

    #endregion

    #region Find Size

    protected BitWidth FindBitWidth(GeneralType type, ILocated location)
    {
        if (!FindBitWidth(type, out BitWidth size, out PossibleDiagnostic? error)) error.ToError(location).Throw();
        return size;
    }
    protected bool FindBitWidth(GeneralType type, out BitWidth size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = default;
        if (!FindSize(type, out int s, out error)) return false;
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

    protected int FindSize(GeneralType type)
    {
        if (!FindSize(type, out int size, out PossibleDiagnostic? sizeError)) sizeError.Throw();
        return size;
    }
    protected int FindSize(GeneralType type, ILocated location)
    {
        if (!FindSize(type, out int size, out PossibleDiagnostic? sizeError)) sizeError.ToError(location).Throw();
        return size;
    }
    protected bool FindSize(GeneralType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error) => type switch
    {
        PointerType v => FindSize(v, out size, out error),
        ReferenceType v => FindSize(v, out size, out error),
        ArrayType v => FindSize(v, out size, out error),
        FunctionType v => FindSize(v, out size, out error),
        StructType v => FindSize(v, out size, out error),
        UnresolvedTemplateType v => FindSize(v, out size, out error),
        VoidType v => FindSize(v, out size, out error),
        AnyType v => FindSize(v, out size, out error),
        PrimitiveType v => FindSize(v, out size, out error),
        AliasType v => FindSize(v, out size, out error),
        EnumType v => FindSize(v, out size, out error),
        TupleType v => FindSize(v, out size, out error),
        _ => throw new UnreachableException(type.GetType().Name),
    };
    protected virtual bool FindSize(ReferenceType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = RuntimeInfo.PointerSize;
        error = null;
        return true;
    }
    protected virtual bool FindSize(PointerType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = RuntimeInfo.PointerSize;
        error = null;
        return true;
    }
    protected virtual bool FindSize(ArrayType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = default;
        error = null;

        if (!type.TryGetLength(out int l))
        {
            error = new PossibleDiagnostic($"Array type doesn't have a length");
            return false;
        }

        if (l == 0)
        {
            size = 0;
            return true;
        }

        if (!FindSize(type.Of, out int elementSize, out error)) return false;

        size = elementSize * l;
        return true;
    }
    protected virtual bool FindSize(FunctionType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = RuntimeInfo.PointerSize;
        error = null;
        return true;
    }
    protected virtual bool FindSize(StructType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = 0;

        foreach (CompiledField field in type.Struct.GetFieldsRecursively())
        {
            GeneralType fieldType = type.ReplaceType(field.Type, out error);
            if (error is not null) return false;
            if (!FindSize(fieldType, out int fieldSize, out error)) return false;
            size += fieldSize;
        }

        error = null;
        return true;
    }
    protected virtual bool FindSize(UnresolvedTemplateType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = new PossibleDiagnostic($"Unresolved template parameter doesn't have a size");
        size = default;
        return false;
    }
    protected virtual bool FindSize(AnyType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = new PossibleDiagnostic($"Any type doesn't have a size");
        size = default;
        return false;
    }
    protected virtual bool FindSize(VoidType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = new PossibleDiagnostic($"Void type doesn't have a size");
        size = default;
        return false;
    }

    protected virtual bool FindSize(PrimitiveType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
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
    protected virtual bool FindSize(UnknownType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = 0;
        error = new PossibleDiagnostic($"Unknown type");
        return false;
    }
    protected virtual bool FindSize(AliasType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error) => FindSize(type.Value, out size, out error);
    protected virtual bool FindSize(EnumType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error) => FindSize(type.Definition.Type, out size, out error);
    protected virtual bool FindSize(TupleType type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        size = 0;

        foreach (GeneralType item in type.Items)
        {
            if (!FindSize(item, out int itemSize, out error)) return false;
            size += itemSize;
        }

        error = null;
        return true;
    }

    protected bool FindSize(CompiledTypeExpression type, out int size, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        if (!CompileType(type, out GeneralType? compiledType, out error))
        {
            size = default;
            return false;
        }
        return FindSize(compiledType, out size, out error);
    }

    #endregion

    public bool GetFieldOffsets(StructType type, [NotNullWhen(true)] out ImmutableDictionary<CompiledField, int>? fields, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        Dictionary<CompiledField, int> result = new();
        fields = default;

        int offset = 0;

        foreach (CompiledField field in type.Struct.GetFieldsRecursively())
        {
            result.Add(field, offset);
            GeneralType fieldType = field.Type;
            fieldType = type.ReplaceType(fieldType, out error);
            if (error is not null) return false;
            if (!FindSize(fieldType, out int fieldSize, out error)) return false;
            offset += fieldSize;
        }

        fields = result.ToImmutableDictionary();
        error = null;
        return true;
    }

    public bool GetFieldOffset(StructType type, string name, [NotNullWhen(true)] out CompiledField? field, [NotNullWhen(true)] out int offset, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        offset = default;
        field = default;
        error = default;

        foreach (CompiledField _field in type.Struct.GetFieldsRecursively())
        {
            if (_field.Identifier == name)
            {
                field = _field;
                return true;
            }

            GeneralType fieldType = _field.Type;
            fieldType = type.ReplaceType(fieldType, out error);
            if (error is not null) return false;
            if (!FindSize(fieldType, out int fieldSize, out error)) return false;

            offset += fieldSize;
        }

        error = new PossibleDiagnostic($"Field `{name}` not found in struct `{type.Struct}`");
        return false;
    }

    protected static bool CompileType(CompiledTypeExpression typeExpression, [NotNullWhen(true)] out GeneralType? type, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        return StatementCompiler.CompileType(typeExpression, out type, out error);
    }

    public bool GetParameterIndex(CompiledParameter parameter, out int index, [NotNullWhen(false)] out PossibleDiagnostic? error)
    {
        error = null;
        index = 0;

        for (int i = 0; i < CompiledParameters.Count; i++)
        {
            if (!Utils.ReferenceEquals(CompiledParameters[i], parameter)) continue;
            index = i;
            return true;
        }

        error = new PossibleDiagnostic($"Parameter `{parameter.Identifier}` not found", parameter);
        return false;
    }
}
