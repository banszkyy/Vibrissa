using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Vibrissa;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Compiler;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Source;
using Vibrissa.Parsing.AST;

namespace Examples;

public struct Point
{
    public int x;
    public int y;
}

/*
    public partial class StatementCompiler
    {
        void Entry(IList<ParsedFile> ParsedFiles, string content, string path, IEnumerable<string> PreprocessorVariables, DiagnosticsCollection diagnostics)
        {
            var uri = new Uri(path, UriKind.Relative);
            //TokenizerResult tokens = StreamTokenizer.Tokenize(content, diagnostics, PreprocessorVariables, uri, TokenizerSettings.Default, null, null);
            TokenizerResult tokens;

            {
                tokens = Tokenizer.Tokenize(
                    content,
                    Diagnostics,
                    PreprocessorVariables,
                    uri,
                    TokenizerSettings.Default);
            }
            Parser.ParserResult ast = Parser.Parser.Parse(tokens.Tokens, uri, diagnostics);
            if (ast.Usings.Any())
            {
                Output.LogDebug("Loading files ...");
            }
            ParsedFiles.Add(new ParsedFile(uri, null, tokens, ast));
        }

        ImmutableArray<ParsedFile> Collect(IList<string> files, Func<string, string> func, DiagnosticsCollection diagnostics, IEnumerable<string> preprocessorVariables)
        {
            List<ParsedFile> ParsedFiles = new List<ParsedFile>();
            for (int i = 0; i < files.Count; i++)
            {
                var file = files[i];
                Entry(ParsedFiles, func(file), file, preprocessorVariables, diagnostics);
            }

            return ParsedFiles.ToImmutableArray();
        }

        CompilerResult CompileMainFile(IList<string> files, string main, Func<string, string> func)
        {

            ImmutableArray<ParsedFile> parsedFiles = Collect(files, func, Diagnostics, PreprocessorVariables);

            foreach (ParsedFile parsedFile in parsedFiles)
            {
                AddAST(parsedFile, parsedFile.File.ToString() != main);
            }

            foreach (ParsedFile parsedFile in parsedFiles)
            {
                if (parsedFile.File.ToString() != main) continue;
                TopLevelStatements.Add((parsedFile.AST.TopLevelStatements, parsedFile.File));
            }

            return CompileInternal(new Uri(main, UriKind.Absolute), parsedFiles);
        }

        public static CompilerResult CompileFile(
    IList<string> file, string main,
    Func<string, string> func,
    CompilerSettings settings,
    DiagnosticsCollection diagnostics)
        {
            StatementCompiler compiler = new StatementCompiler(settings, diagnostics, null);
            return compiler.CompileMainFile(file, main, func);
        }
    }

 */

public static class Test
{
    public static string GetScriptPath([CallerFilePath] string path = null!)
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "Test.vi"));

    static string GetStandardLibraryPath([CallerFilePath] string path = null!)
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "StandardLibrary"));

    static BytecodeProcessor Processor = null!;

    public static UserCall Call(in ExposedFunction function)
    {
        if (function.ArgumentsSize != 0) throw new ArgumentException($"Invalid number of bytes passed to exposed function \"{function.Identifier}\": expected {function.ArgumentsSize} passed {0}");
        return new UserCall(function, Array.Empty<byte>());
    }

    static void Run(UserCall userCall)
    {
        ProcessorState state = new(
            Processor.Settings,
            Processor.Registers,
            Processor.Memory,
            Processor.Code.AsSpan(),
            Processor.ExternalFunctions.Values.AsSpan(),
            default);

        {
            // this is pointing to the last global variable's address
            int globalVariablesAddress = state.Registers.StackPointer;

            state.Registers.StackPointer -= userCall.Function.ReturnValueSize;

            state.Push(userCall.Arguments.AsSpan());

            // Push the return instruction address
            state.Push(state.Registers.CodePointer, Register.CodePointer.BitWidth());

            if (userCall.Function.Flags.HasFlag(FunctionFlags.CapturesGlobalVariables))
            {
                // Push the absolute global address
                state.Push(globalVariablesAddress, Register.StackPointer.BitWidth());
            }
            // Push the previous base pointer
            state.Push(state.Registers.BasePointer, Register.BasePointer.BitWidth());

            state.Registers.BasePointer = state.Registers.StackPointer;
            state.Registers.CodePointer = userCall.Function.InstructionOffset;
        }

        while (!state.IsDone)
        {
            state.Tick();
        }

        state.Pop(userCall.Arguments.Length);
        state.Pop(userCall.Function.ReturnValueSize);

        switch (state.Signal)
        {
            case Signal.PointerOutOfRange:
                throw new RuntimeException($"Pointer out of range ({state.Crash})")
                {
                    Context = state.GetContext()
                };
            case Signal.StackOverflow:
                throw new RuntimeException($"Stack overflow")
                {
                    Context = state.GetContext()
                };
            case Signal.UndefinedExternalFunction:
                throw new RuntimeException($"Undefined external function {state.Crash}")
                {
                    Context = state.GetContext()
                };
            case Signal.UserCrash:
                throw new UserException(HeapUtils.GetString(Processor.Memory, state.Crash) ?? string.Empty)
                {
                    Context = state.GetContext()
                };
        }

        Processor.Registers = state.Registers;
    }

    [NotNull] static UserCall? boot = null;
    [NotNull] static UserCall? close = null;
    [NotNull] static UserCall? tick = null;

    public static void Run()
    {
        string scriptPath = GetScriptPath();
        string standardLibraryPath = GetStandardLibraryPath();
        BytecodeInterpreterSettings settings = BytecodeInterpreterSettings.Default;

        settings.MemorySize = 32 * 1024 * 1024;

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(null);

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "print", (int textPtr, Point p, byte color, bool @fixed, int scale, bool alt) =>
        {
            Console.WriteLine(HeapUtils.GetString(Processor.Memory, textPtr));
            return 0;
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "cos", (float radians) =>
        {
            return (float)Math.Cos(radians);
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "sin", (float radians) =>
        {
            return (float)Math.Sin(radians);
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "pset", (int x, int y, byte color) =>
        {
            // Console.WriteLine($"{x} {y}");
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "btn", (int button) =>
        {
            return true;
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

        MainGeneratorSettings mainGeneratorSettings = MainGeneratorSettings.Default;
        mainGeneratorSettings.CleanupGlobalVariables = false;
        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, mainGeneratorSettings, null, diagnostics);
        //diagnostics.Print(ConsoleLogger.Default);
        diagnostics.Throw();

        boot = Call(generatedCode.ExposedFunctions["boot"]);
        tick = Call(generatedCode.ExposedFunctions["tick"]);
        close = Call(generatedCode.ExposedFunctions["close"]);

        Processor = new BytecodeProcessor(settings, generatedCode.Code, null, generatedCode.DebugInfo, externalFunctions);

        Stopwatch _timer = new();

        {
            _timer.Restart();
            Boot();
            _timer.Stop();

            Console.WriteLine($"{_timer.ElapsedMilliseconds}");
        }

        for (int i = 0; i < 10; i++)
        {
            _timer.Restart();
            Update();
            _timer.Stop();

            Console.WriteLine($"{_timer.ElapsedMilliseconds}");
        }

        Close();
    }

    public static void Run1()
    {
        string scriptPath = GetScriptPath();
        string standardLibraryPath = GetStandardLibraryPath();

        List<IExternalFunction> externalFunctions = BytecodeProcessor.GetExternalFunctions(null);

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "print", (int textPtr, Point p, byte color, bool @fixed, int scale, bool alt) =>
        {
            Console.WriteLine(HeapUtils.GetString(Processor.Memory, textPtr));
            return 0;
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "cos", (float radians) =>
        {
            return (float)Math.Cos(radians);
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "sin", (float radians) =>
        {
            return (float)Math.Sin(radians);
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "pset", (int x, int y, byte color) =>
        {
            // Console.WriteLine($"{x} {y}");
        }));

        externalFunctions.AddExternalFunction(ExternalFunctionSync.Create(externalFunctions.GenerateId(), "btn", (int button) =>
        {
            return true;
        }));

        BytecodeInterpreterSettings settings = new(BytecodeInterpreterSettings.Default)
        {
            MemorySize = 2048,
        };

        List<ExternalConstant> externalConstants = new()
        {
            new ExternalConstant("memory_size", new CompiledValue(settings.MemorySize))
        };

        List<string> allFiles = new();
        GetAllFiles(allFiles, GetStandardLibraryPath(), (file) => file.EndsWith(LanguageConstants.LanguageExtension));

        string program = GetScriptPath();
        allFiles.Add(program);

        DiagnosticsCollection diagnostics = new();
        CompilerSettings compilerSettings = new(CodeGeneratorForMain.DefaultCompilerSettings)
        {
            ExternalFunctions = externalFunctions.ToImmutableArray(),
            ExternalConstants = externalConstants.ToImmutableArray(),
            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                new CallbackSourceProviderAsync((v, cancellationToken) =>
                {
                    if (!v.IsFile) return null;
                    string path = v.AbsolutePath;
                    if (!allFiles.Contains(path)) return null;
                    return Task.FromResult<Stream>(File.OpenRead(path));
                }, GetStandardLibraryPath())
            ),
        };
        MainGeneratorSettings ms = MainGeneratorSettings.Default;
        ms.CleanupGlobalVariables = false;
        CompilerResult compiled = StatementCompiler.CompileFile(program, compilerSettings, diagnostics);
        BytecodeGeneratorResult generatedCode = CodeGeneratorForMain.Generate(compiled, ms, null, diagnostics);
        //diagnostics.Print(ConsoleLogger.Default);
        diagnostics.Throw();

        boot = Call(generatedCode.ExposedFunctions["boot"]);
        tick = Call(generatedCode.ExposedFunctions["tick"]);
        close = Call(generatedCode.ExposedFunctions["close"]);

        Processor = new BytecodeProcessor(settings, generatedCode.Code, null, generatedCode.DebugInfo, externalFunctions);

        Stopwatch _timer = new();

        {
            _timer.Restart();
            Boot();
            _timer.Stop();

            Console.WriteLine($"{_timer.ElapsedMilliseconds}");
        }

        for (int i = 0; i < 10; i++)
        {
            _timer.Restart();
            Update();
            _timer.Stop();

            Console.WriteLine($"{_timer.ElapsedMilliseconds}");
        }

        Close();
    }

    public static void GetAllFiles(IList<string> files, string dir, Func<string, bool>? filter, Func<string, string>? processing = null)
    {
        string[] fls = Directory.GetFiles(dir);
        foreach (string fl in fls)
        {
            if (filter != null)
            {
                if (filter(fl))
                {
                    if (processing != null)
                    {
                        files.Add(processing(fl));
                    }
                    else
                    {
                        files.Add(fl);
                    }
                }
            }
            else
            {
                if (processing != null)
                {
                    files.Add(processing(fl));
                }
                else
                {
                    files.Add(fl);
                }
            }
        }

        string[] subDirs = Directory.GetDirectories(dir);
        foreach (string subDir in subDirs)
        {
            GetAllFiles(files, subDir, filter, processing);
        }
    }

    public static void Boot()
    {
        ProcessorState state = new(
            Processor.Settings,
            Processor.Registers,
            Processor.Memory,
            Processor.Code.AsSpan(),
            Processor.ExternalFunctions.Values.AsSpan(),
            default);

        while (!state.IsDone)
        {
            state.Tick();
        }

        switch (state.Signal)
        {
            case Signal.PointerOutOfRange:
                throw new RuntimeException($"Pointer out of range ({state.Crash})")
                {
                    Context = state.GetContext()
                };
            case Signal.StackOverflow:
                throw new RuntimeException($"Stack overflow")
                {
                    Context = state.GetContext()
                };
            case Signal.UndefinedExternalFunction:
                throw new RuntimeException($"Undefined external function {state.Crash}")
                {
                    Context = state.GetContext()
                };
            case Signal.UserCrash:
                throw new UserException(HeapUtils.GetString(Processor.Memory, state.Crash) ?? string.Empty)
                {
                    Context = state.GetContext()
                };
        }

        Processor.Registers = state.Registers;

        Run(boot);
    }

    public static void Update()
    {
        Run(tick);
    }

    public static void Close()
    {
        Run(close);
    }
}
