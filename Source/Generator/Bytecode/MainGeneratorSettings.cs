using System.Threading;
using Vibrissa.Generators.MSIL;
using Vibrissa.Runtime.Bytecode;

namespace Vibrissa.Generators.Bytecode;

[Flags]
public enum GeneratorOptimizationSettings : uint
{
    None = 0,
    All = uint.MaxValue,
    BytecodeLevel = 1,
    BinaryOperatorFetchSkip = 2,
    IndexerFetchSkip = 4,
    TrimReturnBreak = 8,
    CrashStringOnStack = 16,
    ConditionTrimming = 32,
    TailCall = 64,
}

[ExcludeFromCodeCoverage]
public struct MainGeneratorSettings
{
    public bool GenerateComments;
    public GeneratorOptimizationSettings Optimizations;
    public bool CheckNullPointers;
    public int PointerSize;
    public readonly BitWidth PointerBitWidth => (BitWidth)PointerSize;
    public bool CleanupGlobalVariables;
    public ILGeneratorSettings? ILGeneratorSettings;
    public bool IsExpression;
    public CancellationToken CancellationToken;

    public MainGeneratorSettings(MainGeneratorSettings other)
    {
        GenerateComments = other.GenerateComments;
        Optimizations = other.Optimizations;
        CheckNullPointers = other.CheckNullPointers;
        PointerSize = other.PointerSize;
        CleanupGlobalVariables = other.CleanupGlobalVariables;
        ILGeneratorSettings = other.ILGeneratorSettings;
        IsExpression = other.IsExpression;
        CancellationToken = other.CancellationToken;
    }

    public static MainGeneratorSettings Default => new()
    {
        GenerateComments = true,
        Optimizations = GeneratorOptimizationSettings.All,
        CheckNullPointers = true,
        PointerSize = 4,
        CleanupGlobalVariables = true,
        ILGeneratorSettings = null,
        CancellationToken = CancellationToken.None,
    };
}
