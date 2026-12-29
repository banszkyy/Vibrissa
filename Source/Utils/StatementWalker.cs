using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public static partial class StatementWalkerFilter
{
    public static bool FrameOnlyFilter(INode statement, int _) => statement is not LambdaExpression;
    public static bool All(INode _0, int _1) => true;
    public static bool AllTopLevel(INode _0, int _1) => _1 == 0;
    public static NodePredicate At(SinglePosition p) => (v, _) => v.Position.Range.Contains(p);
    public static NodePredicate At(Range<SinglePosition> p) => (v, _) => RangeUtils.Overlaps(v.Position.Range, p);
    public static NodePredicate Before(SinglePosition p) => (v, _) => v.Position.Range.Start <= p;
    public static NodePredicate After(SinglePosition p) => (v, _) => v.Position.Range.End >= p;

    public delegate bool NodePredicate(INode node, int depth);
}

public static partial class StatementWalker
{
    public static IEnumerable<INode> EnumerateNodes(ParserResult parserResult, StatementWalkerFilter.NodePredicate predicate, int depth = 0)
    {
        foreach (UsingDirective v in parserResult.Usings.IsDefault ? Enumerable.Empty<UsingDirective>() : parserResult.Usings)
        {
            if (!predicate(v, depth)) continue;
            yield return v;
        }

        foreach (INode v in parserResult.TopLevelStatements.IsDefault ? Enumerable.Empty<INode>() : parserResult.TopLevelStatements.SelectMany(v => EnumerateNodes(v, predicate, depth)))
        { yield return v; }

        foreach (FunctionThingDefinition item in parserResult.Functions.Append(parserResult.Operators))
        {
            foreach (INode v in EnumerateNodes(item, predicate, depth)) yield return v;
        }

        foreach (StructDefinition item in parserResult.Structs)
        {
            foreach (INode v in EnumerateNodes(item, predicate, depth)) yield return v;
        }

        foreach (EnumDefinition enumDefinition in parserResult.EnumDefinitions.IsDefault ? ImmutableArray<EnumDefinition>.Empty : parserResult.EnumDefinitions)
        {
            if (!predicate(enumDefinition, depth)) continue;
            yield return enumDefinition;

            foreach (AttributeDecorator attribute in enumDefinition.Attributes)
            {
                if (!predicate(attribute, depth + 1)) continue;
                yield return attribute;

                foreach (INode statement in EnumerateNodes(attribute.Parameters, predicate, depth + 2)) yield return statement;
            }

            foreach (INode statement in EnumerateNodes(enumDefinition.Type, predicate, depth + 1)) yield return statement;

            foreach (EnumMemberDefinition member in enumDefinition.Members)
            {
                if (!predicate(member, depth + 1)) continue;
                yield return member;

                foreach (INode statement in EnumerateNodes(member.Value, predicate, depth + 2)) yield return statement;
            }
        }

        foreach (AliasDefinition aliasDefinition in parserResult.AliasDefinitions.IsDefault ? ImmutableArray<AliasDefinition>.Empty : parserResult.AliasDefinitions)
        {
            if (!predicate(aliasDefinition, depth)) continue;
            yield return aliasDefinition;

            foreach (AttributeDecorator attribute in aliasDefinition.Attributes)
            {
                if (!predicate(attribute, depth + 1)) continue;
                yield return attribute;

                foreach (INode statement in EnumerateNodes(attribute.Parameters, predicate, depth + 2)) yield return statement;
            }

            foreach (INode statement in EnumerateNodes(aliasDefinition.Value, predicate, depth + 1)) yield return statement;
        }
    }

    public static IEnumerable<INode> EnumerateNodes(StructDefinition structDefinition, StatementWalkerFilter.NodePredicate predicate, int depth = 0)
    {
        if (!predicate(structDefinition, depth)) yield break;
        yield return structDefinition;

        foreach (AttributeDecorator attribute in structDefinition.Attributes)
        {
            if (!predicate(attribute, depth + 1)) continue;
            yield return attribute;

            foreach (INode statement in EnumerateNodes(attribute.Parameters, predicate, depth + 2)) yield return statement; 
        }

        foreach (FieldDefinition field in structDefinition.Fields)
        {
            if (!predicate(field, depth + 1)) continue;
            yield return field;

            foreach (AttributeDecorator attribute in field.Attributes)
            {
                if (!predicate(attribute, depth + 2)) continue;
                yield return attribute;

                foreach (INode statement in EnumerateNodes(attribute.Parameters, predicate, depth + 3)) yield return statement; 
            }

            foreach (INode statement in EnumerateNodes(field.Type, predicate, depth + 2)) yield return statement; 
        }

        foreach (FunctionThingDefinition method in structDefinition.Functions.Cast<FunctionThingDefinition>().Append(structDefinition.Operators).Append(structDefinition.GeneralFunctions))
        {
            foreach (INode v in EnumerateNodes(method, predicate, depth + 1)) yield return v;
        }
    }

    public static IEnumerable<INode> EnumerateNodes(FunctionThingDefinition functionDefinition, StatementWalkerFilter.NodePredicate predicate, int depth = 0)
    {
        if (!predicate(functionDefinition, depth)) yield break;
        yield return functionDefinition;

        foreach (AttributeDecorator attribute in functionDefinition.Attributes)
        {
            if (!predicate(attribute, depth + 1)) continue;
            yield return attribute;

            foreach (INode statement in EnumerateNodes(attribute.Parameters, predicate, depth + 2))
            { yield return statement; }
        }

        foreach (ParameterDefinition parameter in functionDefinition.Parameters.Parameters)
        {
            if (!predicate(parameter, depth + 1)) continue;

            foreach (INode statement in EnumerateNodes(parameter.DefaultValue, predicate, depth + 2))
            { yield return statement; }

            foreach (INode statement in EnumerateNodes(parameter.Type, predicate, depth + 2))
            { yield return statement; }
        }

        if (functionDefinition is IHaveType haveType)
        {
            foreach (INode statement in EnumerateNodes(haveType.Type, predicate, depth + 1))
            { yield return statement; }
        }

        if (functionDefinition.Block is not null)
        {
            foreach (INode statement in EnumerateNodes(functionDefinition.Block, predicate, depth + 1))
            { yield return statement; }
        }
    }

    public static IEnumerable<INode> EnumerateNodes(IEnumerable<INode>? statement, StatementWalkerFilter.NodePredicate predicate, int depth = 0)
        => statement?.SelectMany(v => EnumerateNodes(v, predicate, depth)) ?? Enumerable.Empty<INode>();

    public static IEnumerable<INode> EnumerateNodes(INode? statement, StatementWalkerFilter.NodePredicate predicate, int depth = 0) => statement switch
    {
        TypeInstance v => EnumerateNodes(v, predicate, depth),
        Statement v => EnumerateNodes(v, predicate, depth),
        null => Enumerable.Empty<INode>(),
        _ => throw new UnreachableException(statement.GetType().Name),
    };

    public static IEnumerable<INode> EnumerateNodes(TypeInstance? type, StatementWalkerFilter.NodePredicate predicate, int depth = 0)
    {
        if (type is null) yield break;
        if (!predicate(type, depth)) yield break;
        yield return type;

        switch (type)
        {
            case TypeInstanceFunction v:
                foreach (INode w in EnumerateNodes(v.FunctionReturnType, predicate, depth + 1)) yield return w;
                foreach (TypeInstance item in v.FunctionParameterTypes) foreach (INode w in EnumerateNodes(item, predicate)) yield return w;
                break;
            case TypeInstancePointer v:
                foreach (INode w in EnumerateNodes(v.To, predicate, depth + 1)) yield return w;
                break;
            case TypeInstanceReference v:
                foreach (INode w in EnumerateNodes(v.To, predicate, depth + 1)) yield return w;
                break;
            case TypeInstanceSimple v:
                foreach (INode w in EnumerateNodes(v.TemplateArguments, predicate, depth + 1)) yield return w;
                break;
            case TypeInstanceStackArray v:
                foreach (INode w in EnumerateNodes(v.StackArrayOf, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.StackArraySize, predicate, depth + 1)) yield return w;
                break;
            case MissingTypeInstance:
                break;
            default: throw new UnreachableException(type.GetType().Name);
        }
    }

    public static IEnumerable<INode> EnumerateNodes(Statement? type) => EnumerateNodes(type, StatementWalkerFilter.All);
    public static IEnumerable<INode> EnumerateNodes(Statement? statement, StatementWalkerFilter.NodePredicate predicate, int depth = 0)
    {
        if (statement is null) yield break;
        if (!predicate(statement, depth)) yield break;
        yield return statement;

        switch (statement)
        {
            case AnyCallExpression v:
                foreach (INode w in EnumerateNodes(v.Expression, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Arguments, predicate, depth + 1)) yield return w;
                break;
            case MissingArgumentExpression v:
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            case ArgumentExpression v:
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            case BinaryOperatorCallExpression v:
                foreach (INode w in EnumerateNodes(v.Left, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Right, predicate, depth + 1)) yield return w;
                break;
            case ConstructorCallExpression v:
                foreach (INode w in EnumerateNodes(v.Type, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Arguments, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Initialization, predicate, depth + 1)) yield return w;
                break;
            case DereferenceExpression v:
                foreach (INode w in EnumerateNodes(v.Expression, predicate, depth + 1)) yield return w;
                break;
            case FieldExpression v:
                foreach (INode w in EnumerateNodes(v.Object, predicate, depth + 1)) yield return w;
                break;
            case FunctionCallExpression v:
                if (v.Object is not null) foreach (INode w in EnumerateNodes(v.Object, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Arguments, predicate, depth + 1)) yield return w;
                break;
            case GetReferenceExpression v:
                foreach (INode w in EnumerateNodes(v.Expression, predicate, depth + 1)) yield return w;
                break;
            case IdentifierExpression v:
                break;
            case TemplateIdentifierInstanceExpression v:
                foreach (INode w in EnumerateNodes(v.TemplateArguments, predicate, depth + 1)) yield return w;
                break;
            case IndexCallExpression v:
                foreach (INode w in EnumerateNodes(v.Object, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Index, predicate, depth + 1)) yield return w;
                break;
            case LambdaExpression v:
                //foreach (var item in v.Parameters.Parameters)
                //{
                //    EnumerateNodes(item.Type, callback);
                //}
                foreach (INode w in EnumerateNodes(v.Body, predicate, depth + 1)) yield return w;
                break;
            case ListExpression v:
                foreach (INode w in EnumerateNodes(v.Values, predicate, depth + 1)) yield return w;
                break;
            case PackExpression v:
                foreach (INode w in EnumerateNodes(v.Values, predicate, depth + 1)) yield return w;
                break;
            case LiteralExpression v:
                break;
            case ManagedTypeCastExpression v:
                foreach (INode w in EnumerateNodes(v.Expression, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Type, predicate, depth + 1)) yield return w;
                break;
            case NewInstanceExpression v:
                foreach (INode w in EnumerateNodes(v.Type, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Initialization, predicate, depth + 1)) yield return w;
                break;
            case ReinterpretExpression v:
                foreach (INode w in EnumerateNodes(v.PrevStatement, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Type, predicate, depth + 1)) yield return w;
                break;
            case UnaryOperatorCallExpression v:
                foreach (INode w in EnumerateNodes(v.Expression, predicate, depth + 1)) yield return w;
                break;
            case ShortOperatorCall v:
                foreach (INode w in EnumerateNodes(v.Target, predicate, depth + 1)) yield return w;
                break;
            case Block v:
                foreach (INode w in EnumerateNodes(v.Statements, predicate, depth + 1)) yield return w;
                break;
            case CompoundAssignmentStatement v:
                foreach (INode w in EnumerateNodes(v.Target, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            case IfBranchStatement v:
                foreach (INode w in EnumerateNodes(v.Condition, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Body, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Else, predicate, depth + 1)) yield return w;
                break;
            case ElseBranchStatement v:
                foreach (INode w in EnumerateNodes(v.Body, predicate, depth + 1)) yield return w;
                break;
            case ForLoopStatement v:
                foreach (INode w in EnumerateNodes(v.Initialization, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Condition, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Step, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Body, predicate, depth + 1)) yield return w;
                break;
            case InstructionLabelDeclaration v:
                foreach (AttributeDecorator attribute in v.Attributes)
                {
                    if (!predicate(attribute, depth + 1)) continue;
                    yield return attribute;

                    foreach (INode w in EnumerateNodes(attribute.Parameters, predicate, depth + 2))
                    { yield return w; }
                }
                break;
            case KeywordCallStatement v:
                foreach (INode w in EnumerateNodes(v.Arguments, predicate, depth + 1)) yield return w;
                break;
            case SimpleAssignmentStatement v:
                foreach (INode w in EnumerateNodes(v.Target, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            case VariableDefinition v:
                foreach (AttributeDecorator attribute in v.Attributes)
                {
                    if (!predicate(attribute, depth + 1)) continue;
                    yield return attribute;

                    foreach (INode w in EnumerateNodes(attribute.Parameters, predicate, depth + 2))
                    { yield return w; }
                }
                foreach (INode w in EnumerateNodes(v.Type, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.InitialValue, predicate, depth + 1)) yield return w;
                break;
            case WhileLoopStatement v:
                foreach (INode w in EnumerateNodes(v.Condition, predicate, depth + 1)) yield return w;
                foreach (INode w in EnumerateNodes(v.Body, predicate, depth + 1)) yield return w;
                break;
            case EmptyStatement:
                break;
            case TemplateArgumentListExpression v:
                foreach (INode w in EnumerateNodes(v.Arguments, predicate, depth + 1)) yield return w;
                break;
            case ArgumentListExpression v:
                foreach (INode w in EnumerateNodes(v.Arguments, predicate, depth + 1)) yield return w;
                break;
            case MissingExpression:
            case MissingStatement:
                break;
            case TemplateArgumentExpressionType v:
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            case TemplateArgumentExpressionValue v:
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            case InitializationExpression v:
                foreach (INode w in EnumerateNodes(v.Values, predicate, depth + 1)) yield return w;
                break;
            case InitializationExpressionItem v:
                foreach (INode w in EnumerateNodes(v.Value, predicate, depth + 1)) yield return w;
                break;
            default: throw new UnreachableException(statement.GetType().Name);
        }
    }
}
