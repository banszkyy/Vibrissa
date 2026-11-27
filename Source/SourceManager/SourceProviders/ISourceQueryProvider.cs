namespace Vibrissa.Source;

public interface ISourceQueryProvider
{
    IEnumerable<Uri> GetQuery(string requestedFile, Uri? currentFile);
}

