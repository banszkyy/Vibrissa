using Vibrissa.Parsing.AST;

namespace Vibrissa;

public static class LanguageConstants
{
    public const string LanguageExtension = ".vi";
    public const string LanguageId = "vibrissa";

    public static ImmutableArray<string> KeywordList { get; } = ImmutableArray.Create
    (
        DeclarationKeywords.Struct,
        DeclarationKeywords.Using,
        DeclarationKeywords.Alias,
        DeclarationKeywords.Enum,

        ModifierKeywords.Temp,
        ModifierKeywords.This,
        ModifierKeywords.Const,
        ModifierKeywords.Inline,

        TypeKeywords.Void,
        TypeKeywords.Any,

        TypeKeywords.U8,
        TypeKeywords.I8,
        TypeKeywords.U16,
        TypeKeywords.I16,
        TypeKeywords.U32,
        TypeKeywords.I32,
        TypeKeywords.U64,
        TypeKeywords.I64,
        TypeKeywords.F32,

        ProtectionKeywords.Private,
        ProtectionKeywords.Export,

        StatementKeywords.Pack,
        StatementKeywords.Var,
        StatementKeywords.As,
        StatementKeywords.New,
        StatementKeywords.Delete,
        StatementKeywords.Sizeof
    );
}
