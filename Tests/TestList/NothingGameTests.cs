using System.Collections.Immutable;
using System.Numerics;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Compiler;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;

namespace Vibrissa.Tests;

[TestClass, TestCategory("Main")]
public class NothingGameTests
{
    const string RootPath = "/home/bb/Projects/Nothing-DOTS/Assets/StreamingAssets";

    static ImmutableArray<IExternalFunction> GetExternalFunctions() => ImmutableArray.Create<IExternalFunction>(
        new ExternalFunctionStub(1, "stdout", ExternalFunctionGenerator.SizeOf<byte>(), 0),
        new ExternalFunctionStub(2, "stdin", 0, ExternalFunctionGenerator.SizeOf<byte>()),

        ExternalFunctionSync.Create<float, float>(3, "sqrt", MathF.Sqrt),
        //ExternalFunctionSync.Create<float, float, float>(4, "atan2", MathF.Atan2),
        ExternalFunctionSync.Create<float, float>(5, "sin", MathF.Sin),
        ExternalFunctionSync.Create<float, float>(6, "cos", MathF.Cos),
        ExternalFunctionSync.Create<float, float>(7, "tan", MathF.Tan),
        ExternalFunctionSync.Create<float, float>(8, "asin", MathF.Asin),
        ExternalFunctionSync.Create<float, float>(9, "acos", MathF.Acos),
        ExternalFunctionSync.Create<float, float>(10, "atan", MathF.Atan),
        ExternalFunctionSync.Create<float, float, float>(11, "atan2", MathF.Atan2),

        ExternalFunctionSync.Create<int>(9, "random", static int () => Random.Shared.Next()),

        new ExternalFunctionStub(12, "send", ExternalFunctionGenerator.SizeOf<int, int, byte>(), 0),
        new ExternalFunctionStub(13, "receive", ExternalFunctionGenerator.SizeOf<int, int, byte>(), ExternalFunctionGenerator.SizeOf<int>()),

        new ExternalFunctionStub(12, "wsend", ExternalFunctionGenerator.SizeOf<int, int, float, float>(), 0),
        new ExternalFunctionStub(13, "wreceive", ExternalFunctionGenerator.SizeOf<int, int, int>(), ExternalFunctionGenerator.SizeOf<int>()),

        new ExternalFunctionStub(14, "radar", 0, 0),

        new ExternalFunctionStub(15, "toglobal", ExternalFunctionGenerator.SizeOf<int>(), 0),
        new ExternalFunctionStub(16, "tolocal", ExternalFunctionGenerator.SizeOf<int>(), 0),
        new ExternalFunctionStub(17, "toglobald", ExternalFunctionGenerator.SizeOf<int>(), 0),
        new ExternalFunctionStub(18, "tolocald", ExternalFunctionGenerator.SizeOf<int>(), 0),

        ExternalFunctionSync.Create(19, "time", static float () => (float)DateTimeOffset.UtcNow.TimeOfDay.TotalSeconds),

        new ExternalFunctionStub(18, "debug", ExternalFunctionGenerator.SizeOf<Vector3, byte>(), 0),
        new ExternalFunctionStub(19, "ldebug", ExternalFunctionGenerator.SizeOf<Vector3, byte>(), 0),
        new ExternalFunctionStub(20, "debug_label", ExternalFunctionGenerator.SizeOf<Vector3, int>(), 0),
        new ExternalFunctionStub(21, "ldebug_label", ExternalFunctionGenerator.SizeOf<Vector3, int>(), 0),

        new ExternalFunctionStub(22, "dequeue_command", ExternalFunctionGenerator.SizeOf<int>(), ExternalFunctionGenerator.SizeOf<int>()),

        new ExternalFunctionStub(23, "gui_create", ExternalFunctionGenerator.SizeOf<int>(), 0),
        new ExternalFunctionStub(24, "gui_destroy", ExternalFunctionGenerator.SizeOf<int>(), 0),
        new ExternalFunctionStub(25, "gui_update", ExternalFunctionGenerator.SizeOf<int>(), 0),

        new ExternalFunctionStub(26, "pendrive_plug", 0, 0),
        new ExternalFunctionStub(27, "pendrive_unplug", 0, 0),
        new ExternalFunctionStub(28, "pendrive_read", ExternalFunctionGenerator.SizeOf<int, int, int>(), ExternalFunctionGenerator.SizeOf<int>()),
        new ExternalFunctionStub(29, "pendrive_write", ExternalFunctionGenerator.SizeOf<int, int, int>(), ExternalFunctionGenerator.SizeOf<int>()),

        new ExternalFunctionStub(30, "attributes_query", ExternalFunctionGenerator.SizeOf<int, int>(), ExternalFunctionGenerator.SizeOf<bool>())
    );

    [TestMethod]
    [DataRow("pc.vi")]
    [DataRow("radar-1.vi")]
    [DataRow("unit-6.vi")]
    public void Scripts(string name)
    {
        DiagnosticsCollection diagnostics = new();
        CompilerResult compiled = StatementCompiler.CompileFile($"{RootPath}/{name}", new CompilerSettings(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = GetExternalFunctions(),
            PreprocessorVariables = PreprocessorVariables.Normal,
            CompileEverything = true,
            Optimizations = OptimizationSettings.All,
        }, diagnostics);
        diagnostics.Throw();

        CodeGeneratorForMain.Generate(
            compiled,
            new MainGeneratorSettings(MainGeneratorSettings.Default)
            {
                Optimizations = GeneratorOptimizationSettings.All,
                ILGeneratorSettings = new Generators.MSIL.ILGeneratorSettings()
                {
                    AllowCrash = false,
                    AllowHeap = false,
                    AllowPointers = true,
                    AllowUnsafePointers = true,
                },
            },
            null,
            diagnostics);
        diagnostics.Throw();
    }
}
