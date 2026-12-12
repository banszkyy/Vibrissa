using Vibrissa.Logging;
using Vibrissa.Runtime.Bytecode;

namespace Vibrissa.Compiler;

public partial class StatementCompiler
{
    public static readonly ImmutableDictionary<string, (Register Register, PrimitiveType Type)> RegisterKeywords = new Dictionary<string, (Register Register, PrimitiveType Type)>()
    {
        { "IP", (Register.CodePointer, PrimitiveType.I32) },
        { "SP", (Register.StackPointer, PrimitiveType.I32) },
        { "BP", (Register.BasePointer, PrimitiveType.I32) },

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

        { "MEow", (Register.MEow, PrimitiveType.I32) },
    }.ToImmutableDictionary();

    public StatementCompiler(CompilerSettings settings, DiagnosticsCollection diagnostics, ITraceLogger? logger)
    {
        Frames = new();

        CompilableFunctions = new();
        CompilableOperators = new();
        CompilableGeneralFunctions = new();

        Diagnostics = diagnostics;
        Settings = settings;

        ExternalFunctions = settings.ExternalFunctions;
        ExternalConstants = settings.ExternalConstants;
        PreprocessorVariables = settings.PreprocessorVariables;
        UserDefinedAttributes = settings.UserDefinedAttributes.IsDefault ? ImmutableArray<UserDefinedAttribute>.Empty : settings.UserDefinedAttributes;

        InternalConstants = new Dictionary<string, GeneralType>()
        {
            //{ "heap_start", PrimitiveType.I32 }
        }.ToImmutableDictionary();

        Logger = logger;
    }
}
