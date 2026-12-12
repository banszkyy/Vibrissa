using Vibrissa.Compiler;
using Vibrissa.Generators.MSIL;
using Vibrissa.Logging;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Runtime.Debug;
using Vibrissa.Source;

namespace Vibrissa.Generators.Bytecode;

public class InstructionLabel
{
    public static readonly InstructionLabel Invalid = new(-2, default);

    public int Address;
    public bool Keep;
    public readonly int Id;

    public bool IsMarked => Address >= 0;

    public InstructionLabel(int address, int id)
    {
        Address = address;
        Id = id;
    }

    public PreparationInstructionOperand Relative(int additionalOffset = 0) => new(this, false, additionalOffset);
    public PreparationInstructionOperand Absolute(int additionalOffset = 0) => new(this, true, additionalOffset);

    public override string ToString() => Id.ToString();
}

record struct CompiledScope(ImmutableArray<CompiledCleanup> Variables, bool IsFunction);

class GeneratedInstructionLabel : IHaveInstructionOffset
{

}

class GeneratedVariable
{
    public int MemoryAddress { get; set; }
}

public partial class CodeGeneratorForMain : CodeGenerator
{
    class RegisterUsage
    {
        public readonly struct Auto : IDisposable, IEquatable<Auto>
        {
            readonly CodeGeneratorForMain generator;
            readonly GeneralPurposeRegister register;

            public Register Register => register;

            public Auto(CodeGeneratorForMain generator, GeneralPurposeRegister register)
            {
                this.generator = generator;
                this.register = register;

                this.generator.Registers.UsedRegisters.Add(this.register);
            }

            public void Dispose()
            {
                generator.Registers.UsedRegisters.Remove(register);
                generator.Code.FinishUsingRegister(register);
            }

            public override string ToString() => register.ToString();

            public override bool Equals(object? obj) => obj is Auto other && register == other.register;
            public bool Equals(Auto other) => register == other.register;
            public override int GetHashCode() => register.GetHashCode();
            public static bool operator ==(Auto left, Auto right) => left.register == right.register;
            public static bool operator !=(Auto left, Auto right) => left.register != right.register;
        }

        readonly HashSet<GeneralPurposeRegister> UsedRegisters = new();
        readonly CodeGeneratorForMain generator;

        public RegisterUsage(CodeGeneratorForMain generator)
        {
            this.generator = generator;
        }

        public bool IsFree(GeneralPurposeRegister register)
        {
            foreach (GeneralPurposeRegister item in UsedRegisters)
            {
                if (item.Identifier != register.Identifier) continue;
                if (item.Slice is RegisterSlice.R or RegisterSlice.D or RegisterSlice.W) return false;
                if (register.Slice is RegisterSlice.R or RegisterSlice.D or RegisterSlice.W) return false;
                if (register.Slice == item.Slice) return false;
                return true;
            }
            return true;
        }

        public Auto GetFree(BitWidth bitWidth)
        {
            ReadOnlySpan<RegisterSlice> registerSlices = bitWidth switch
            {
                BitWidth._8 => stackalloc[] { RegisterSlice.L, RegisterSlice.H },
                BitWidth._16 => stackalloc[] { RegisterSlice.W },
                BitWidth._32 => stackalloc[] { RegisterSlice.D },
                BitWidth._64 => stackalloc[] { RegisterSlice.R },
                _ => throw new UnreachableException(),
            };

            foreach (RegisterIdentifier identifier in Enum.GetValues(typeof(RegisterIdentifier)))
            {
                foreach (RegisterSlice slice in registerSlices)
                {
                    GeneralPurposeRegister reg = new(identifier, slice);
                    if (IsFree(reg))
                    {
                        return new Auto(generator, reg);
                    }
                }
            }

            throw new InternalExceptionWithoutContext("No registers avaliable");
        }
    }

    readonly struct UndefinedOffset
    {
        public Location CallerLocation { get; }
        public TemplateInstance<IHaveInstructionOffset> Called { get; }

        public UndefinedOffset(ILocated caller, TemplateInstance<IHaveInstructionOffset> called)
        {
            CallerLocation = caller.Location;
            Called = called;
        }

        public UndefinedOffset(Location callerLocation, TemplateInstance<IHaveInstructionOffset> called)
        {
            CallerLocation = callerLocation;
            Called = called;
        }
    }

    class ControlFlowFrame
    {
        public InstructionLabel Label;
        public bool IsSkipping;

        public ControlFlowFrame(InstructionLabel label)
        {
            Label = label;
        }
    }

    readonly struct GeneratedString
    {
        public readonly ImmutableArray<byte> Value;
        public readonly int Offset;

        public GeneratedString(ImmutableArray<byte> value, int offset)
        {
            Value = value;
            Offset = offset;
        }
    }

    public static readonly CompilerSettings DefaultCompilerSettings = new()
    {
        RuntimeInfo = new()
        {
            PointerSize = 4,
        },
        ArrayLengthType = PrimitiveType.I32,
        BooleanType = PrimitiveType.U8,
        ExitCodeType = PrimitiveType.I32,
        SizeofStatementType = PrimitiveType.I32,
        Optimizations = OptimizationSettings.All,
        ExternalConstants = ImmutableArray<ExternalConstant>.Empty,
        ExternalFunctions = ImmutableArray<IExternalFunction>.Empty,
        PreprocessorVariables = PreprocessorVariables.Normal,
        SourceProviders = ImmutableArray.Create<ISourceProvider>(
            FileSourceProvider.Instance
        ),
    };

    protected override RuntimeInfo RuntimeInfo => new()
    {
        PointerSize = 4,
    };

    readonly CodeGeneratorForIL? ILGenerator;

    #region Fields

    readonly ImmutableArray<IExternalFunction> ExternalFunctions;
    readonly List<(ExternalFunctionScopedSync Function, ExternalFunctionScopedSyncCallback Reference)> GeneratedUnmanagedFunctions = new();
    readonly Dictionary<CompiledLabelDeclaration, GeneratedInstructionLabel> GeneratedInstructionLabels = new();
    readonly Dictionary<CompiledVariableDefinition, GeneratedVariable> GeneratedVariables = new();
    readonly List<TemplateInstance<ICompiledFunctionDefinition>> GeneratedFunctions = new();

    readonly Stack<CompiledScope> CleanupStack2;
    ICompiledFunctionDefinition? CurrentContext;

    readonly Stack<ControlFlowFrame> ReturnInstructions;
    readonly Stack<ControlFlowFrame> BreakInstructions;

    readonly BytecodeEmitter Code;

    readonly List<UndefinedOffset> UndefinedFunctionOffsets;

    readonly RegisterUsage Registers;

    GeneralType? CurrentReturnType;
    [MemberNotNullWhen(true, nameof(CurrentReturnType))]
    bool CanReturn => CurrentReturnType is not null;

    readonly Stack<ScopeInformation> CurrentScopeDebug = new();
    readonly MainGeneratorSettings Settings;

    readonly Stack<int> ScopeSizes = new();

    //readonly List<GeneratedString> Strings = new();

    #endregion

    public static readonly ImmutableDictionary<string, (Register Register, PrimitiveType Type)> RegisterKeywords = new Dictionary<string, (Register Register, PrimitiveType Type)>()
    {
        { "IP", (Register.CodePointer, PrimitiveType.I32) },
        { "SP", (Register.CodePointer, PrimitiveType.I32) },
        { "BP", (Register.CodePointer, PrimitiveType.I32) },

        { "EAX", (Register.EAX, PrimitiveType.I32) },
        { "EBX", (Register.EBX, PrimitiveType.I32) },
        { "ECX", (Register.ECX, PrimitiveType.I32) },
        { "EDX", (Register.EDX, PrimitiveType.I32) },

        { "AX", (Register.AX, PrimitiveType.I16) },
        { "BX", (Register.BX, PrimitiveType.I16) },
        { "CX", (Register.CX, PrimitiveType.I16) },
        { "DX", (Register.DX, PrimitiveType.I16) },

        { "AH", (Register.AH, PrimitiveType.I8) },
        { "BH", (Register.BH, PrimitiveType.I8) },
        { "CH", (Register.CH, PrimitiveType.I8) },
        { "DH", (Register.DH, PrimitiveType.I8) },

        { "AL", (Register.AL, PrimitiveType.I8) },
        { "BL", (Register.BL, PrimitiveType.I8) },
        { "CL", (Register.CL, PrimitiveType.I8) },
        { "DL", (Register.DL, PrimitiveType.I8) },
    }.ToImmutableDictionary();

    public CodeGeneratorForMain(CompilerResult compilerResult, MainGeneratorSettings settings, DiagnosticsCollection diagnostics) : base(compilerResult, diagnostics)
    {
#if TRIMMED
        ILGenerator = null;
        if (settings.ILGeneratorSettings.HasValue)
        {
            Diagnostics.Add(Diagnostic.Warning($"Emitting MSIL isn't supported by this build of the compiler"));
        }
#else
        ILGenerator = settings.ILGeneratorSettings.HasValue ? new CodeGeneratorForIL(compilerResult, new DiagnosticsCollection(), settings.ILGeneratorSettings.Value, null) : null;
#endif  
        ExternalFunctions = compilerResult.ExternalFunctions;
        CleanupStack2 = new();
        ReturnInstructions = new();
        BreakInstructions = new();
        UndefinedFunctionOffsets = new();
        Settings = settings;
        Registers = new(this);
        DebugInfo = new(compilerResult.RawTokens.Select(v => new KeyValuePair<Uri, ImmutableArray<Tokens.Token>>(v.File, v.Tokens.Tokens)))
        {
            StackOffsets = new()
            {
                SavedBasePointer = SavedBasePointerOffset,
                SavedCodePointer = SavedCodePointerOffset,
            }
        };
        Code = new BytecodeEmitter()
        {
            Optimizations = settings.Optimizations,
            DebugInfo = DebugInfo,
        };
    }

    public static BytecodeGeneratorResult Generate(
        CompilerResult compilerResult,
        MainGeneratorSettings settings,
        ITraceLogger? logger,
        DiagnosticsCollection diagnostics)
        => new CodeGeneratorForMain(compilerResult, settings, diagnostics)
        .GenerateCode(compilerResult, settings);
}
