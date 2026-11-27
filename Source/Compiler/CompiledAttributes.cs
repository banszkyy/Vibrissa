using Vibrissa.Parsing.AST;

namespace Vibrissa.Compiler;

public static class CompiledAttributes
{
    public static bool TryGetAttribute(this IEnumerable<AttributeDecorator> attributes, string key, [NotNullWhen(true)] out AttributeDecorator? value)
    {
        value = null;
        foreach (AttributeDecorator attribute in attributes)
        {
            if (attribute.Identifier.Content != key) continue;
            if (value is not null) return false;
            value = attribute;
        }
        return value is not null;
    }
}
