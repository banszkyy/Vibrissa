using Vibrissa.Compiler;

namespace Vibrissa.Parsing.AST;

public static class DeclarationKeywords
{
    public const string Struct = "struct";
    public const string Using = "using";
    public const string Alias = "alias";
    public const string Enum = "enum";

    public static readonly ImmutableArray<string> List = ImmutableArray.Create(
        Struct,
        Using,
        Alias,
        Enum
    );
}

public static class TypeKeywords
{
    public const string Void = "void";
    public const string Any = "any";

    public const string U8 = "u8";
    public const string I8 = "i8";
    public const string U16 = "u16";
    public const string I16 = "i16";
    public const string U32 = "u32";
    public const string I32 = "i32";
    public const string U64 = "u64";
    public const string I64 = "i64";
    public const string F32 = "f32";

    public static ImmutableArray<string> List { get; } = ImmutableArray.Create
    (
        Void,
        Any,
        U8,
        I8,
        U16,
        I16,
        U32,
        I32,
        U64,
        I64,
        F32
    );

    public static ImmutableDictionary<string, PrimitiveTypeKind> PrimitiveTypes { get; } = new Dictionary<string, PrimitiveTypeKind>()
    {
        { U8, PrimitiveTypeKind.U8 },
        { I8, PrimitiveTypeKind.I8 },
        { U16, PrimitiveTypeKind.U16 },
        { I16, PrimitiveTypeKind.I16 },
        { U32, PrimitiveTypeKind.U32 },
        { I32, PrimitiveTypeKind.I32 },
        { U64, PrimitiveTypeKind.U64 },
        { I64, PrimitiveTypeKind.I64 },
        { F32, PrimitiveTypeKind.F32 },
    }.ToImmutableDictionary();
}

public static class ProtectionKeywords
{
    public const string Private = "private";
    public const string Export = "export";

    public static readonly ImmutableArray<string> List = ImmutableArray.Create(
        Private,
        Export
    );
}

public static class ModifierKeywords
{
    public const string Temp = "temp";
    public const string This = "this";
    public const string Const = "const";
    public const string Inline = "inline";

    public static readonly ImmutableArray<string> List = ImmutableArray.Create(
        Temp,
        This,
        Const,
        Inline
    );
}

public static class StatementKeywords
{
    public const string If = "if";
    public const string Else = "else";
    public const string While = "while";
    public const string For = "for";
    public const string Return = "return";
    public const string Goto = "goto";
    public const string Crash = "crash";
    public const string Delete = "delete";
    public const string New = "new";
    public const string Pack = "pack";
    public const string Type = "type";
    public const string This = "this";
    public const string As = "as";
    public const string Var = "var";
    public const string Break = "break";
    public const string Continue = "continue";
    public const string Sizeof = "sizeof";

    public static readonly ImmutableArray<string> List = ImmutableArray.Create(
        If,
        Else,
        While,
        For,
        Return,
        Goto,
        Crash,
        Delete,
        New,
        Pack,
        Type,
        This,
        As,
        Var,
        Break,
        Continue,
        Sizeof
    );
}

public static class LanguageOperators
{
    public static HashSet<string> UnaryOperators { get; } = new HashSet<string>()
    {
        UnaryOperatorCallExpression.LogicalNOT,
        UnaryOperatorCallExpression.BinaryNOT,
        UnaryOperatorCallExpression.UnaryPlus,
        UnaryOperatorCallExpression.UnaryMinus,
    };

    public static HashSet<string> BinaryOperators { get; } = new HashSet<string>()
    {
        BinaryOperatorCallExpression.CompLT,
        BinaryOperatorCallExpression.CompGT,
        BinaryOperatorCallExpression.CompEQ,
        BinaryOperatorCallExpression.CompNEQ,
        BinaryOperatorCallExpression.CompLEQ,
        BinaryOperatorCallExpression.CompGEQ,

        BinaryOperatorCallExpression.Addition,
        BinaryOperatorCallExpression.Subtraction,
        BinaryOperatorCallExpression.Multiplication,
        BinaryOperatorCallExpression.Division,
        BinaryOperatorCallExpression.Modulo,
        BinaryOperatorCallExpression.LogicalAND,
        BinaryOperatorCallExpression.LogicalOR,
        BinaryOperatorCallExpression.BitwiseAND,
        BinaryOperatorCallExpression.BitwiseOR,
        BinaryOperatorCallExpression.BitwiseXOR,
        BinaryOperatorCallExpression.BitshiftLeft,
        BinaryOperatorCallExpression.BitshiftRight,
    };

    public static ImmutableDictionary<string, int> Precedencies { get; } = new Dictionary<string, int>()
    {
        { BinaryOperatorCallExpression.BitwiseOR, 4 },
        { BinaryOperatorCallExpression.BitwiseAND, 4 },
        { BinaryOperatorCallExpression.BitwiseXOR, 4 },
        { BinaryOperatorCallExpression.BitshiftLeft, 4 },
        { BinaryOperatorCallExpression.BitshiftRight, 4 },

        { BinaryOperatorCallExpression.CompEQ, 5 },
        { BinaryOperatorCallExpression.CompNEQ, 5 },
        { BinaryOperatorCallExpression.CompLEQ, 5 },
        { BinaryOperatorCallExpression.CompGEQ, 5 },

        { "=", 10 },

        { "+=", 11 },
        { "-=", 11 },

        { "*=", 12 },
        { "/=", 12 },
        { "%=", 12 },

        { BinaryOperatorCallExpression.CompLT, 20 },
        { BinaryOperatorCallExpression.CompGT, 20 },

        { BinaryOperatorCallExpression.Addition, 30 },
        { BinaryOperatorCallExpression.Subtraction, 30 },

        { BinaryOperatorCallExpression.Multiplication, 31 },
        { BinaryOperatorCallExpression.Division, 31 },
        { BinaryOperatorCallExpression.Modulo, 31 },

        { "++", 40 },
        { "--", 40 },

        { BinaryOperatorCallExpression.LogicalAND, 2 },
        { BinaryOperatorCallExpression.LogicalOR, 2 },
    }.ToImmutableDictionary();
}
