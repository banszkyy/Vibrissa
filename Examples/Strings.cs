using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Vibrissa;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Compiler;
using Vibrissa.Logging;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Source;

namespace Examples;

public static class Strings
{
    static string GetScriptPath([CallerFilePath] string path = null!)
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "strings.vi"));

    static string GetStandardLibraryPath([CallerFilePath] string path = null!)
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "StandardLibrary"));

    public static void Run()
    {
        string scriptPath = GetScriptPath();
        string standardLibraryPath = GetStandardLibraryPath();

        byte[] memory = new byte[BytecodeInterpreterSettings.Default.MemorySize];

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(StandardIO.Instance);

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "str", (int stringPtr) =>
        {
            string? value = HeapUtils.GetString(memory, stringPtr);
            Console.WriteLine($"String was passed: \"{value}\"");
        }));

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
        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, MainGeneratorSettings.Default, null, diagnostics);
        diagnostics.Print(ConsoleDiagnosticsLogger.Default);
        diagnostics.Throw();

        BytecodeProcessor interpreter = new(
            BytecodeInterpreterSettings.Default,
            generatedCode.Code,
            memory,
            generatedCode.DebugInfo,
            externalFunctions,
            generatedCode.GeneratedUnmanagedFunctions
        );

        interpreter.RunUntilCompletion();

        // Converting the string to bytes
        byte[] text = Encoding.Unicode.GetBytes("拜拜");

        // Allocating memory for the string and for the null character
        UserCall allocCall = interpreter.Call(generatedCode.ExposedFunctions["alloc"], text.Length + 2);
        interpreter.RunUntilCompletion();

        // Copying the text bytes into the memory
        text.CopyTo(interpreter.Memory.AsSpan()[allocCall.Result!.To<int>()..]);
        // Adding a null character to the end
        ((Span<byte>)interpreter.Memory).Set(allocCall.Result!.To<int>() + text.Length, '\0');

        // Calling the exposed function with the pointer to the string
        interpreter.Call(generatedCode.ExposedFunctions["str"], allocCall.Result!.To<int>());
        interpreter.RunUntilCompletion();
    }
}
