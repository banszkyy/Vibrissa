namespace Vibrissa.Runtime.Bytecode;

public struct HotFunctions
{
    public ulong Cycle;
    public int CurrentHotFunction;
    public int CurrentHotFunctionDepth;
    public ulong HotFunctionStarted;
}
