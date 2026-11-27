using System.Collections.Immutable;
using Vibrissa;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Compiler;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Source;

namespace Vibrissa.Tests;

[TestClass, TestCategory("Source Provider")]
public class SourceProviderTests
{
    [TestMethod]
    public void TestHttp()
    {
        using HttpServer server = new("http://localhost:6789/", new Dictionary<string, string>()
        {
            {
                "/main.vi",
                """
                using stdlib;
                using stdlib;

                u8[] message = "Hello world";
                Print(&message);
                """
            },
            {
                "/stdlib.vi",
                """
                [External("stdout")]
                void Print(u8 c);

                export void Print(u8[]* message)
                {
                    for (i32 i = 0; message[i]; i++)
                    {
                        Print(message[i]);
                    }
                }
                """
            },
        });

        DiagnosticsCollection diagnostics = new();

        AsciiBuilder output = new();

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(new FixedIO(string.Empty, output));

        CompilerResult compiled = StatementCompiler.CompileFile("http://localhost:6789/main.vi", new CompilerSettings(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = externalFunctions.ToImmutableArray(),
            PreprocessorVariables = PreprocessorVariables.Normal,
            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                new HttpSourceProvider()
            ),
        }, diagnostics);

        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, MainGeneratorSettings.Default, null, diagnostics);
        //diagnostics.Print(ConsoleLogger.Default);
        diagnostics.Throw();

        BytecodeProcessor interpreter = new(
            BytecodeInterpreterSettings.Default,
            generatedCode.Code,
            null,
            generatedCode.DebugInfo,
            externalFunctions,
            generatedCode.GeneratedUnmanagedFunctions
        );

        while (interpreter.Tick()) ;

        Assert.AreEqual(
            "Hello world",
            output.ToString()
        );
        Assert.AreEqual(server.RequestCount, server.Routes.Count);
    }

    [Ignore]
    [TestMethod]
    public void TestGithub()
    {
        DiagnosticsCollection diagnostics = new();

        AsciiBuilder output = new();

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(new FixedIO(string.Empty, output));

        CompilerResult compiled = StatementCompiler.CompileFile("https://raw.githubusercontent.com/banszkyy/Vibrissa/refs/heads/master/Examples/hello_world.vi", new CompilerSettings(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = externalFunctions.ToImmutableArray(),
            PreprocessorVariables = PreprocessorVariables.Normal,
            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                new HttpSourceProvider(),
                new FileSourceProvider()
                {
                    AllowLocalFilesFromWeb = true,
                    ExtraDirectories = [
                        $"{Project.Path}/StandardLibrary"
                    ],
                }
            ),
        }, diagnostics);

        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, MainGeneratorSettings.Default, null, diagnostics);
        //diagnostics.Print(ConsoleLogger.Default);
        diagnostics.Throw();

        BytecodeProcessor interpreter = new(
            BytecodeInterpreterSettings.Default,
            generatedCode.Code,
            null,
            generatedCode.DebugInfo,
            externalFunctions,
            generatedCode.GeneratedUnmanagedFunctions
        );

        while (interpreter.Tick()) ;

        Assert.AreEqual(
            "Hello world!\r\n",
            output.ToString()
        );
    }

    [TestMethod]
    public void TestCallback()
    {
        DiagnosticsCollection diagnostics = new();

        AsciiBuilder output = new();

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(new FixedIO(string.Empty, output));

        CompilerResult compiled = StatementCompiler.CompileFile($"{Project.Path}/Examples/hello_world.vi", new CompilerSettings(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = externalFunctions.ToImmutableArray(),
            PreprocessorVariables = PreprocessorVariables.Normal,
            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                new CallbackSourceProviderAsync(static (file, cancellationToken) =>
                {
                    if (!file.IsFile) return null;
                    if (!File.Exists(file.AbsolutePath)) return null;
                    return Task.FromResult<Stream>(File.OpenRead(file.AbsolutePath));
                }, $"{Project.Path}/StandardLibrary")
            ),
        }, diagnostics);

        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, MainGeneratorSettings.Default, null, diagnostics);
        //diagnostics.Print(ConsoleLogger.Default);
        diagnostics.Throw();

        BytecodeProcessor interpreter = new(
            BytecodeInterpreterSettings.Default,
            generatedCode.Code,
            null,
            generatedCode.DebugInfo,
            externalFunctions,
            generatedCode.GeneratedUnmanagedFunctions
        );

        while (interpreter.Tick()) ;

        Assert.AreEqual(
            "Hello world!\r\n",
            output.ToString()
        );
    }

    [TestMethod]
    public void TestMemory()
    {
        DiagnosticsCollection diagnostics = new();

        AsciiBuilder output = new();

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(new FixedIO(string.Empty, output));

        CompilerResult compiled = StatementCompiler.CompileFile("memory:///script", new CompilerSettings(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = externalFunctions.ToImmutableArray(),
            PreprocessorVariables = PreprocessorVariables.Normal,
            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                new MemorySourceProvider(new Dictionary<string, string>()
                {
                    { "/script", File.ReadAllText($"{Project.Path}/Examples/hello_world.vi") }
                }),
                new FileSourceProvider()
                {
                    ExtraDirectories = [
                        $"{Project.Path}/StandardLibrary"
                    ],
                }
            ),
        }, diagnostics);

        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, MainGeneratorSettings.Default, null, diagnostics);
        //diagnostics.Print(ConsoleLogger.Default);
        diagnostics.Throw();

        BytecodeProcessor interpreter = new(
            BytecodeInterpreterSettings.Default,
            generatedCode.Code,
            null,
            generatedCode.DebugInfo,
            externalFunctions,
            generatedCode.GeneratedUnmanagedFunctions
        );

        while (interpreter.Tick()) ;

        Assert.AreEqual(
            "Hello world!\r\n",
            output.ToString()
        );
    }
}
