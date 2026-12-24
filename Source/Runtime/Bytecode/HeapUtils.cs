using System.Runtime.InteropServices;
using Vibrissa.Compiler;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime.Bytecode;

namespace Vibrissa.Runtime;

public static class HeapUtils
{
    static bool CheckString(ReadOnlySpan<byte> heap, int pointer)
    {
        if (pointer <= 0 || pointer + 1 >= heap.Length)
        { return false; }
        while (pointer + 1 < heap.Length)
        {
            if (heap.Get<char>(pointer) == '\0') return true;
            pointer += sizeof(char);
        }
        return false;
    }

    public static unsafe string? GetString(ReadOnlySpan<byte> heap, int pointer)
    {
        if (!CheckString(heap, pointer)) return null;

        fixed (byte* ptr = heap)
        {
            return Marshal.PtrToStringUni((nint)ptr + pointer);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct HeapBlock
    {
        public readonly bool IsUsed;
        public readonly int Size;
        public readonly int Ptr;
        public readonly int Next;

        public override string ToString() => $"{Ptr} ({Size}b {(IsUsed ? "USED" : "FREE")})";
    }

    const string GetBlockIdentifier = "memprof_block_get";
    const string FreeIdentifier = "free";

    static bool PrepareAnalyzeMemory(
        FrozenDictionary<string, ExposedFunction>? exposedFunctions,
        [NotNullWhen(true)] out ExposedFunction getBlock,
        [NotNullWhen(false)] out string? error)
    {
        getBlock = default;

        if (exposedFunctions is null)
        {
            error = $"There are no exposed functions avaliable";
            return false;
        }

        if (!exposedFunctions.TryGetValue(GetBlockIdentifier, out getBlock))
        {
            error = $"Exposed function \"{GetBlockIdentifier}\" not found";
            return false;
        }

        if (getBlock.ArgumentsSize != sizeof(int))
        {
            error = $"Exposed function \"{GetBlockIdentifier}\" must have 1 parameter of type `{TypeKeywords.I32}`";
            return false;
        }

        unsafe
        {
            if (getBlock.ReturnValueSize != sizeof(HeapBlock))
            {
                error = $"Exposed function \"{GetBlockIdentifier}\" has an invalid return type";
                return false;
            }
        }

        error = null;
        return true;
    }

    static bool PrepareGc(
        FrozenDictionary<string, ExposedFunction>? exposedFunctions,
        [NotNullWhen(true)] out ExposedFunction free,
        [NotNullWhen(false)] out string? error)
    {
        free = default;

        if (exposedFunctions is null)
        {
            error = $"There are no exposed functions avaliable";
            return false;
        }

        if (!exposedFunctions.TryGetValue(FreeIdentifier, out free))
        {
            error = $"Exposed function \"{FreeIdentifier}\" not found";
            return false;
        }

        if (free.ArgumentsSize != sizeof(int))
        {
            error = $"Exposed function \"{FreeIdentifier}\" must have 1 parameter of pointer type";
            return false;
        }

        if (free.ReturnValueSize != 0)
        {
            error = $"Exposed function \"{FreeIdentifier}\" has an invalid return type";
            return false;
        }

        error = null;
        return true;
    }

    public static bool AnalyzeMemorySync(
        BytecodeProcessor bytecodeProcessor,
        FrozenDictionary<string, ExposedFunction> exposedFunctions,
        [NotNullWhen(true)] out ImmutableArray<HeapBlock> blocks,
        [NotNullWhen(false)] out string? error)
    {
        blocks = ImmutableArray<HeapBlock>.Empty;

        if (!PrepareAnalyzeMemory(exposedFunctions, out ExposedFunction getBlock, out error)) return false;

        BytecodeProcessor processor = new(
            bytecodeProcessor,
            bytecodeProcessor.Memory.ToArray()
        );
        processor.Registers.CodePointer = processor.Code.Length;

        List<HeapBlock> result = new();

        int next = -1;
        while (true)
        {
            HeapBlock block = processor.CallSync(getBlock, next).To<HeapBlock>();
            if (block.Ptr >= 0) result.Add(block);
            if (block.Next < 0) break;
            next = block.Next;
        }

        blocks = result.ToImmutableArray();
        return true;
    }

    public class AnalyzeMemoryTask
    {
        public readonly List<HeapBlock> Blocks;
        public string? Error;
        public bool IsDone => Error != null || _isDone;

        readonly BytecodeProcessor BytecodeProcessor;
        readonly ExposedFunction GetBlock;

        int NextPtr;
        UserCall? LastUserCall;
        bool _isDone;

        AnalyzeMemoryTask(BytecodeProcessor bytecodeProcessor, ExposedFunction getBlock)
        {
            Blocks = new List<HeapBlock>();
            Error = null;

            BytecodeProcessor = bytecodeProcessor;
            GetBlock = getBlock;

            NextPtr = -1;
            LastUserCall = null;
        }

        public static bool Create(
            BytecodeProcessor bytecodeProcessor,
            FrozenDictionary<string, ExposedFunction> exposedFunctions,
            [NotNullWhen(true)] out AnalyzeMemoryTask? task,
            [NotNullWhen(false)] out string? error)
        {
            if (!PrepareAnalyzeMemory(exposedFunctions, out ExposedFunction getBlock, out error))
            {
                task = null;
                return false;
            }

            BytecodeProcessor processor = new(
                bytecodeProcessor,
                bytecodeProcessor.Memory.ToArray()
            );
            processor.Registers.CodePointer = processor.Code.Length;

            task = new AnalyzeMemoryTask(processor, getBlock);
            return true;
        }

        public bool Tick(int tickCount)
        {
            if (_isDone) return true;

            if (LastUserCall is null) LastUserCall = BytecodeProcessor.Call(GetBlock, NextPtr);

            for (int i = 0; i < tickCount && LastUserCall.Result is null; i++)
            {
                BytecodeProcessor.Tick();
            }

            if (LastUserCall.Result is null) return false;

            HeapBlock block = LastUserCall.Result.To<HeapBlock>();
            LastUserCall = null;
            NextPtr = block.Next;
            Blocks.Add(block);

            return _isDone = NextPtr < 0;
        }
    }

    public static void GC(Span<byte> memory, CompilerResult compilerResult, BytecodeGeneratorResult bytecodeGeneratorResult, ImmutableArray<ExternalFunctionScopedSync> scopedExternalFunctions)
    {
        BytecodeProcessor bytecodeProcessor = new(
            new BytecodeInterpreterSettings(BytecodeInterpreterSettings.Default)
            {
                MemorySize = memory.Length,
            },
            bytecodeGeneratorResult.Code,
            memory.ToArray(),
            bytecodeGeneratorResult.DebugInfo,
            compilerResult.ExternalFunctions,
            scopedExternalFunctions
        );

        if (!AnalyzeMemorySync(bytecodeProcessor, bytecodeGeneratorResult.ExposedFunctions, out ImmutableArray<HeapBlock> blocks, out string? error))
        {
#if UNITY_EDITOR
            UnityEngine.Debug.LogWarning(error);
#else
            System.Diagnostics.Debug.WriteLine(error);
#endif
            return;
        }

        HashSet<int> pointers = new();

        MarkPointers(memory, compilerResult, blocks, pointers);

        if (!PrepareGc(bytecodeGeneratorResult.ExposedFunctions, out ExposedFunction freeFunc, out error))
        {
#if UNITY_EDITOR
            UnityEngine.Debug.LogWarning(error);
#else
            System.Diagnostics.Debug.WriteLine(error);
#endif
            return;
        }

        foreach (HeapBlock item in blocks)
        {
            if (item.IsUsed && !pointers.Contains(item.Ptr))
            {
#if UNITY_EDITOR
                UnityEngine.Debug.Log($"Disposing block {item.Ptr} size {item.Size}b");
#else
                System.Diagnostics.Debug.WriteLine($"Disposing block {item.Ptr} size {item.Size}b");
#endif
                bytecodeProcessor.CallSync(freeFunc, item.Ptr);
            }
        }
    }

    static int FindSize(GeneralType type) => type switch
    {
        PointerType => 4,
        ReferenceType => 4,
        ArrayType v => FindSize(v),
        FunctionType => 4,
        StructType v => FindSize(v),
        UnresolvedTemplateType => throw new InvalidOperationException(),
        VoidType => throw new InvalidOperationException(),
        AnyType => throw new InvalidOperationException(),
        PrimitiveType v => FindSize(v),
        AliasType v => FindSize(v.Value),
        EnumType v => FindSize(v.Definition.Type),
        TupleType v => FindSize(v),
        _ => throw new UnreachableException(type.GetType().Name),
    };
    static int FindSize(ArrayType type)
    {
        if (!type.TryGetLength(out int l)) throw new InvalidOperationException();
        if (l == 0) return 0;
        return FindSize(type.Of) * l;
    }
    static int FindSize(StructType type)
    {
        int size = 0;
        foreach (CompiledField field in type.Struct.GetFieldsRecursively())
        {
            GeneralType fieldType = type.ReplaceType(field.Type, out PossibleDiagnostic? error);
            if (error is not null) throw new InvalidOperationException();
            size += FindSize(fieldType);
        }
        return size;
    }
    static int FindSize(PrimitiveType type) => type.Type switch
    {
        PrimitiveTypeKind.U8 => 1,
        PrimitiveTypeKind.I8 => 1,
        PrimitiveTypeKind.U16 => 2,
        PrimitiveTypeKind.I16 => 2,
        PrimitiveTypeKind.U32 => 4,
        PrimitiveTypeKind.I32 => 4,
        PrimitiveTypeKind.U64 => 8,
        PrimitiveTypeKind.I64 => 8,
        PrimitiveTypeKind.F32 => 4,
        _ => throw new UnreachableException(type.Type.ToString()),
    };
    static int FindSize(TupleType type)
    {
        int size = 0;
        foreach (GeneralType item in type.Items) size += FindSize(item);
        return size;
    }

    static void MarkPointers(Span<byte> memory, CompilerResult source, ImmutableArray<HeapBlock> blocks, HashSet<int> pointers)
    {
        int offset = memory.Length;
        offset -= 4; // exit code

        foreach (CompiledVariableDefinition item in source.Statements.OfType<CompiledVariableDefinition>().Reverse())
        {
            offset -= FindSize(item.Type);
            MarkPointers(memory, offset, item.Type, blocks, pointers);
        }
    }

    static void MarkPointers(Span<byte> memory, int offset, GeneralType type, ImmutableArray<HeapBlock> blocks, HashSet<int> pointers)
    {
        switch (type.FinalValue)
        {
            case IReferenceType v:
                int pointerValue = memory.Get<int>(offset);
                if (pointerValue > 0 && pointerValue < memory.Length && pointers.Add(pointerValue))
                {
                    MarkPointers(memory, pointerValue, v.To, blocks, pointers);
                }
                break;
            case FunctionType v:
                if (v.HasClosure) throw new System.NotSupportedException();
                break;
            case ArrayType v:
                int elementSize = FindSize(v.Of);
                if (v.TryGetLength(out int l))
                {
                    for (int i = 0; i < l; i++)
                    {
                        MarkPointers(memory, offset, v.Of, blocks, pointers);
                        offset += elementSize;
                    }
                }
                else
                {
                    foreach (HeapBlock block in blocks)
                    {
                        if (offset < block.Ptr || offset >= block.Ptr + block.Size) continue;

                        while (offset + elementSize < block.Ptr + block.Size)
                        {
                            MarkPointers(memory, offset, v.Of, blocks, pointers);
                            offset += elementSize;
                        }

                        break;
                    }
                }
                break;
            case TupleType v:
                foreach (GeneralType item in v.Items)
                {
                    MarkPointers(memory, offset, item, blocks, pointers);
                    offset += FindSize(item);
                }
                break;
            case StructType v:
                foreach (CompiledField item in v.Struct.GetFieldsRecursively())
                {
                    GeneralType fieldType = GeneralType.TryInsertTemplateParameters(item.Type, v.TemplateArguments);
                    MarkPointers(memory, offset, fieldType, blocks, pointers);
                    offset += FindSize(fieldType);
                }
                break;
        }
    }
}

[ExcludeFromCodeCoverage]
public static class BytecodeHeapImplementation
{
    const uint BlockStatusMask = 0x80000000;
    const uint BlockSizeMask = 0x7fffffff;
    public const int HeaderSize = sizeof(uint);

    public static int GetUsedSize(ReadOnlySpan<byte> heap)
    {
        int used = 0;
        int i = 0;
        while (i + HeaderSize < 127)
        {
            (int blockSize, bool blockIsUsed) = GetHeader(heap, i);
            if (blockIsUsed) used += blockSize;
            i += blockSize + HeaderSize;
        }
        return used;
    }

    public static (int Size, bool Allocated) GetHeader(ReadOnlySpan<byte> memory, int headerPointer) => (
        (memory.Get<uint>(headerPointer) & BlockSizeMask).I32(),
        (memory.Get<uint>(headerPointer) & BlockStatusMask) != 0
    );
}

[ExcludeFromCodeCoverage]
public static class BrainfuckHeapImplementation
{
    const byte BlockStatusMask = 0x80;
    const byte BlockSizeMask = 0x7f;
    public const int HeaderSize = sizeof(byte);

    public static int GetUsedSize(ReadOnlySpan<byte> heap)
    {
        int used = 0;
        int i = 0;
        while (i + HeaderSize < 127)
        {
            (int blockSize, bool blockIsUsed) = GetHeader(heap, i);
            if (blockIsUsed) used += blockSize;
            i += blockSize + HeaderSize;
        }
        return used;
    }

    public static (int Size, bool Allocated) GetHeader(ReadOnlySpan<byte> memory, int headerPointer) => (
        (memory.Get<byte>(headerPointer) & BlockSizeMask).I32(),
        (memory.Get<byte>(headerPointer) & BlockStatusMask) != 0
    );
}
