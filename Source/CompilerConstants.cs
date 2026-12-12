namespace Vibrissa.Compiler;

public static class AttributeConstants
{
    public const string ExternalIdentifier = "External";
    public const string InternalIdentifier = "Internal";
    public const string ExposeIdentifier = "Expose";
    public const string BuiltinIdentifier = "Builtin";
    public const string MSILIncompatibleIdentifier = "MSILIncompatible";
    public const string InternalType = "InternalType";

    public static readonly ImmutableArray<string> List = ImmutableArray.Create(
        ExternalIdentifier,
        InternalIdentifier,
        ExposeIdentifier,
        BuiltinIdentifier,
        MSILIncompatibleIdentifier,
        InternalType
    );
}

public static class InternalTypes
{
    public const string Integer = "integer";
    public const string Float = "float";
    public const string String = "string";
    public const string Char = "char";
    public const string Boolean = "boolean";

    public static readonly ImmutableArray<string> List = ImmutableArray.Create(
        Integer,
        Float,
        String,
        Char,
        Boolean
    );
}

public static class BuiltinFunctions
{
    public static ImmutableDictionary<string, BuiltinFunction> Prototypes { get; } = new Dictionary<string, BuiltinFunction>()
    {
        {
            Allocate, new BuiltinFunction(
                v => v.SameAs(PointerType.Any),
                v => v.SameAs(PrimitiveTypeKind.U8)
                  || v.SameAs(PrimitiveTypeKind.I8)
                  || v.SameAs(PrimitiveTypeKind.U16)
                  || v.SameAs(PrimitiveTypeKind.I16)
                  || v.SameAs(PrimitiveTypeKind.U32)
                  || v.SameAs(PrimitiveTypeKind.I32)
                  || v.SameAs(PrimitiveTypeKind.U64)
                  || v.SameAs(PrimitiveTypeKind.I64)
            )
        },
        {
            Free, new BuiltinFunction(
                v => v.SameAs(VoidType.Void),
                v => v.SameAs(PointerType.Any)
            )
        },
        {
            InitializeHeap, new BuiltinFunction(
                v => v.SameAs(VoidType.Void)
            )
        },
    }.ToImmutableDictionary();

    public const string Allocate = "alloc";
    public const string Free = "free";
    public const string InitializeHeap = "init_heap";
}

public static class BuiltinFunctionIdentifiers
{
    public const string Initializer = "init";
    public const string Deinitializer = "deinit";
    public const string IndexerGet = "indexer_get";
    public const string IndexerSet = "indexer_set";

    public static readonly ImmutableArray<string> All = ImmutableArray.Create(
        Initializer,
        Deinitializer,
        IndexerGet,
        IndexerSet
    );
}

public static class ExternalFunctionNames
{
    public const string StdOut = "stdout";
    public const string StdIn = "stdin";
}
