namespace Vibrissa.Source;

public interface IVersionProvider
{
    bool TryGetVersion(Uri uri, out ulong version);
}
