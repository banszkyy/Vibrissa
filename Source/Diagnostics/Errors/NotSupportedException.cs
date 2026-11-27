namespace Vibrissa;

[ExcludeFromCodeCoverage]
public sealed class NotSupportedException : LanguageExceptionAt
{
    public NotSupportedException(string message, Position position, Uri file) : base(message, position, file) { }
    public NotSupportedException(string message, IPositioned position, Uri file) : base(message, position.Position, file) { }
    public NotSupportedException(string message, ILocated location) : base(message, location.Location.Position, location.Location.File) { }
}
