namespace Vibrissa.Tokens;

public enum TokenAnalyzedType
{
    None,
    Attribute,
    Type,
    TypeAlias,
    Struct,
    Keyword,
    FunctionName,
    VariableName,
    FieldName,
    ParameterName,
    Statement,
    BuiltinType,
    TemplateParameter,
    ConstantName,
    MathOperator,
    OtherOperator,
    TypeModifier,
    InstructionLabel,
    Enum,
    EnumMember,
}
