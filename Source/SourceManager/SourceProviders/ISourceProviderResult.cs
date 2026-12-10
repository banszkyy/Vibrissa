namespace Vibrissa.Source;

public interface ISourceProviderResult
{
    Uri? ResolvedUri { get; }
    SourceProviderResultType Type { get; }
    string? ErrorMessage { get; }
}
