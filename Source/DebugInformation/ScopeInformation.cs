namespace Vibrissa.Runtime.Debug;

[ExcludeFromCodeCoverage]
public struct ScopeInformation
{
    public SourceCodeLocation Location;
    public List<StackElementInformation> Stack;
}
