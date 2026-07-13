using System.Text;

namespace EdgeGuard.Host.Protocol;

/// <summary>
/// Accumulates UTF-8 bytes and yields complete newline-delimited messages.
/// Rejects any single message that would exceed <see cref="ProtocolConstants.MaxMessageBytes"/>.
/// </summary>
public sealed class NdjsonFramer
{
    private readonly List<byte> _buffer = new(4096);

    public IEnumerable<string> Push(ReadOnlySpan<byte> data)
    {
        var results = new List<string>();

        foreach (var b in data)
        {
            if (b == (byte)'\n')
            {
                if (_buffer.Count > 0)
                {
                    // Trim optional CR before LF
                    var count = _buffer.Count;
                    if (count > 0 && _buffer[count - 1] == (byte)'\r')
                    {
                        count--;
                    }

                    if (count > ProtocolConstants.MaxMessageBytes)
                    {
                        _buffer.Clear();
                        throw new OversizedMessageException(count);
                    }

                    results.Add(Encoding.UTF8.GetString(_buffer.GetRange(0, count).ToArray()));
                    _buffer.Clear();
                }

                continue;
            }

            if (_buffer.Count >= ProtocolConstants.MaxMessageBytes)
            {
                _buffer.Clear();
                throw new OversizedMessageException(ProtocolConstants.MaxMessageBytes + 1);
            }

            _buffer.Add(b);
        }

        return results;
    }

    public void Reset() => _buffer.Clear();
}

public sealed class OversizedMessageException : Exception
{
    public OversizedMessageException(int size)
        : base($"Message size {size} exceeds maximum of {ProtocolConstants.MaxMessageBytes} bytes.")
    {
        Size = size;
    }

    public int Size { get; }
}
