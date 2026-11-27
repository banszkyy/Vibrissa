using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Vibrissa;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Compiler;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Source;

namespace Examples;

public static class ExecutionManager
{
    static string GetScriptPath([CallerFilePath] string path = null!)
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "execution_manager.vi"));

    static string GetStandardLibraryPath([CallerFilePath] string path = null!)
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "StandardLibrary"));

    [NotNull] static BytecodeProcessor? BytecodeProcessor = null;

    static ExposedFunction InitFunction;
    static ExposedFunction TickFunction;
    static ExposedFunction EndFunction;

    public static void Run()
    {
        string scriptPath = GetScriptPath();
        string standardLibraryPath = GetStandardLibraryPath();

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(StandardIO.Instance);
        DiagnosticsCollection diagnostics = new();
        CompilerResult compiled = StatementCompiler.CompileFile(scriptPath, new CompilerSettings(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = externalFunctions.ToImmutableArray(),
            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                new FileSourceProvider()
                {
                    ExtraDirectories = new string[]
                    {
                        standardLibraryPath
                    },
                }
            ),
        }, diagnostics);
        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, new MainGeneratorSettings(MainGeneratorSettings.Default)
        {
            CleanupGlobalVariables = false,
        }, null, diagnostics);
        diagnostics.Throw();

        BytecodeProcessor = new(
            BytecodeInterpreterSettings.Default,
            generatedCode.Code,
            null,
            generatedCode.DebugInfo,
            externalFunctions,
            generatedCode.GeneratedUnmanagedFunctions
        );

        InitFunction = generatedCode.ExposedFunctions["init"];
        TickFunction = generatedCode.ExposedFunctions["tick"];
        EndFunction = generatedCode.ExposedFunctions["end"];

        Simulate();
    }

    static void Simulate()
    {
        BytecodeProcessor.RunUntilCompletion();

        BytecodeProcessor.CallSync(InitFunction);

        for (int i = 0; i < 10; i++)
        {
            BytecodeProcessor.CallSync(TickFunction);
        }

        BytecodeProcessor.CallSync(EndFunction);
    }
}
