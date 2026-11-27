using System.Text;
using Vibrissa.Compiler;
using Vibrissa.Runtime;
using Vibrissa.Runtime.Brainfuck;
using Vibrissa.Runtime.Debug;

namespace Vibrissa.Tests;

public static class BrainfuckRunner
{
    public readonly struct BrainfuckResult : IResult
    {
        public readonly string StdOutput { get; }

        public readonly byte ExitCode => Memory[0];
        int IResult.ExitCode => ExitCode;

        public readonly int CodePointer { get; }
        public readonly int MemoryPointer { get; }

        public readonly byte[] Memory { get; }

        public BrainfuckResult(string stdOut, InterpreterBase interpreter)
        {
            StdOutput = stdOut;

            CodePointer = interpreter.CodePointer;
            MemoryPointer = interpreter.MemoryPointer;

            Memory = interpreter.Memory;
        }
    }

    public static Generators.Brainfuck.BrainfuckGeneratorSettings BrainfuckGeneratorSettings => new(Generators.Brainfuck.BrainfuckGeneratorSettings.Default)
    {
        GenerateDebugInformation = false,
        ShowProgress = false,
    };

    public static byte[] GenerateBrainfuckMemory(int length)
    {
        byte[] result = new byte[length];
        int offset = Generators.Brainfuck.HeapCodeHelper.GetOffsettedStart(BrainfuckGeneratorSettings.HeapStart) + (Generators.Brainfuck.HeapCodeHelper.BlockSize * BrainfuckGeneratorSettings.HeapSize) + Generators.Brainfuck.HeapCodeHelper.DataOffset;
        result[offset] = 126;
        return result;
    }

    public static (BrainfuckResult Normal, BrainfuckResult Compact, BrainfuckResult Unoptimized) Run(string file, string input)
    {
        BrainfuckResult resultNormal;
        BrainfuckResult resultCompact;
        BrainfuckResult resultUnoptimized;

        InputBuffer inputBuffer;
        List<byte> stdOutput = new();

        void OutputCallback(byte data) => stdOutput.Add(data);
        byte InputCallback() => inputBuffer.Read();

        DiagnosticsCollection diagnostics = new();
        CompilerResult compiled;
        Generators.Brainfuck.BrainfuckGeneratorResult generated;

        try
        {
            compiled = StatementCompiler.CompileFile(file, new CompilerSettings(Utils.GetCompilerSettings(Generators.Brainfuck.CodeGeneratorForBrainfuck.DefaultCompilerSettings))
            {
                Optimizations = OptimizationSettings.All,
            }, diagnostics);
            generated = Generators.Brainfuck.CodeGeneratorForBrainfuck.Generate(compiled, BrainfuckGeneratorSettings, null, diagnostics);
        }
        catch
        {
            diagnostics.Throw();
            throw;
        }

        diagnostics.Throw();

        diagnostics = new DiagnosticsCollection();
        CompilerResult compiledUnoptimized = StatementCompiler.CompileFile(file, new CompilerSettings(Utils.GetCompilerSettings(Generators.Brainfuck.CodeGeneratorForBrainfuck.DefaultCompilerSettings))
        {
            Optimizations = OptimizationSettings.None,
        }, diagnostics);
        Generators.Brainfuck.BrainfuckGeneratorResult generatedUnoptimized = Generators.Brainfuck.CodeGeneratorForBrainfuck.Generate(compiledUnoptimized, new Generators.Brainfuck.BrainfuckGeneratorSettings(BrainfuckGeneratorSettings)
        { DontOptimize = true }, null, diagnostics);
        diagnostics.Throw();

        {
            inputBuffer = new(input);
            stdOutput.Clear();

            Interpreter interpreter = new(OutputCallback, InputCallback);
            interpreter.LoadCode(generated.Code, generated.DebugInfo);
            interpreter.DebugInfo = new CompiledDebugInformation(generated.DebugInfo);
            interpreter.Run();

            resultNormal = new BrainfuckResult(Encoding.UTF8.GetString(stdOutput.ToArray()), interpreter);
        }

        {
            inputBuffer = new(input);
            stdOutput.Clear();

            InterpreterCompact interpreter = new(OutputCallback, InputCallback);
            interpreter.LoadCode(generated.Code, generated.DebugInfo);
            interpreter.DebugInfo = new CompiledDebugInformation(generated.DebugInfo);
            interpreter.Run();

            resultCompact = new BrainfuckResult(Encoding.UTF8.GetString(stdOutput.ToArray()), interpreter);
        }

        {
            inputBuffer = new(input);
            stdOutput.Clear();

            InterpreterCompact interpreter = new(OutputCallback, InputCallback);
            interpreter.LoadCode(generatedUnoptimized.Code, generatedUnoptimized.DebugInfo);
            interpreter.DebugInfo = new CompiledDebugInformation(generatedUnoptimized.DebugInfo);
            interpreter.Run();

            resultUnoptimized = new BrainfuckResult(Encoding.UTF8.GetString(stdOutput.ToArray()), interpreter);
        }

        return (resultNormal, resultCompact, resultUnoptimized);
    }
}
