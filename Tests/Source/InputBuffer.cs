using System.Text;

namespace Vibrissa.Tests;

public sealed class InputBuffer(string buffer)
{
    int i;
    readonly byte[] _buffer = Encoding.UTF8.GetBytes(buffer);

    public byte Read()
    {
        if (i >= _buffer.Length) throw new EndOfStreamException();
        return _buffer[i++];
    }
}
