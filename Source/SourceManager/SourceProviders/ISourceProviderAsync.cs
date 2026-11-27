using System.Threading;

namespace Vibrissa.Source;

public interface ISourceProviderAsync : ISourceProvider
{
    SourceProviderResultAsync TryLoad(string requestedFile, Uri? currentFile, CancellationToken cancellationToken = default);
}
