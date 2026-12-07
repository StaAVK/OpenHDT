using System.Text;
using System.Threading.Channels;

namespace OpenHdt.Gdb.Rsp;

/// <summary>
/// Packets over a stream. A reader of its own takes the stream apart all the time, so that 0x03 is seen while the CPU
/// runs and the server waits for it to stop. Acknowledgments go until <see cref="NoAck"/> is set
/// (<c>QStartNoAckMode</c>).
/// </summary>
internal sealed class RspConnection : IAsyncDisposable
{
    private readonly Stream _stream;
    private readonly Action<string>? _trace;
    private readonly Channel<RspInput> _packets = Channel.CreateUnbounded<RspInput>();
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private int _interrupts;

    public RspConnection(Stream stream, Action<string>? trace = null)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _trace = trace;
        _reader = Task.Run(ReadLoopAsync);
    }

    /// <summary>No more <c>+</c>/<c>-</c> either way.</summary>
    public bool NoAck { get; set; }

    /// <summary>The next packet or interrupt; null when the client went away.</summary>
    public async ValueTask<RspInput?> ReadAsync(CancellationToken ct = default)
    {
        while (await _packets.Reader.WaitToReadAsync(ct))
        {
            while (_packets.Reader.TryRead(out var input))
            {
                // an interrupt in the queue only wakes the reader: TryTakeInterrupt may have taken it already
                if (!input.IsInterrupt)
                    return input;

                if (Interlocked.Exchange(ref _interrupts, 0) > 0)
                    return RspInput.Interruption;
            }
        }

        return null;
    }

    /// <summary>Takes a 0x03 that came while the CPU ran; packets stay queued.</summary>
    public bool TryTakeInterrupt() => Interlocked.Exchange(ref _interrupts, 0) > 0;

    /// <summary>The client went away.</summary>
    public bool IsClosed => _reader.IsCompleted;

    public ValueTask SendAsync(string payload, CancellationToken ct = default) =>
        SendAsync(Encoding.Latin1.GetBytes(payload), ct);

    public async ValueTask SendAsync(byte[] payload, CancellationToken ct = default)
    {
        await _write.WaitAsync(ct);
        try
        {
            _trace?.Invoke($"-> {Show(payload)}");
            await _stream.WriteAsync(RspFrame.Encode(payload), ct);
            await _stream.FlushAsync(ct);
        }
        finally
        {
            _write.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _stream.DisposeAsync();
        try
        {
            await _reader;
        }
        catch (Exception)
        {
            // the reader ends by the closed stream; how is of no interest any more
        }

        _stop.Dispose();
        _write.Dispose();
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[4096];
        var packet = new List<byte>();
        // 0: between packets, 1: in a packet, 2 and 3: the two digits of the checksum
        int state = 0;
        int checksum = 0;
        try
        {
            while (true)
            {
                int read = await _stream.ReadAsync(buffer, _stop.Token);
                if (read == 0)
                    break;

                for (int i = 0; i < read; i++)
                {
                    byte b = buffer[i];
                    switch (state)
                    {
                        case 0 when b == RspFrame.Start:
                            packet.Clear();
                            state = 1;
                            break;
                        case 0 when b == RspFrame.Interrupt:
                            _trace?.Invoke("<- ^C");
                            Interlocked.Increment(ref _interrupts);
                            _packets.Writer.TryWrite(RspInput.Interruption);
                            break;
                        case 0:
                            // + and - of the client, and noise between packets
                            break;
                        case 1 when b == RspFrame.End:
                            state = 2;
                            break;
                        case 1:
                            packet.Add(b);
                            break;
                        case 2:
                            checksum = HexDigit(b) << 4;
                            state = 3;
                            break;
                        default:
                            checksum |= HexDigit(b);
                            state = 0;
                            await TakeAsync([.. packet], (byte)checksum);
                            break;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            _packets.Writer.TryComplete();
        }
    }

    private async ValueTask TakeAsync(byte[] escaped, byte checksum)
    {
        bool good = RspFrame.Checksum(escaped) == checksum;
        if (!NoAck)
        {
            await _write.WaitAsync();
            try
            {
                await _stream.WriteAsync(new[] { good ? RspFrame.Ack : RspFrame.Nack });
                await _stream.FlushAsync();
            }
            finally
            {
                _write.Release();
            }
        }

        if (!good && !NoAck)
        {
            _trace?.Invoke($"<- bad checksum: {Show(escaped)}");

            return;
        }

        var payload = RspFrame.Unescape(escaped);
        _trace?.Invoke($"<- {Show(payload)}");
        _packets.Writer.TryWrite(RspInput.Packet(payload));
    }

    private static int HexDigit(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => 0,
    };

    private static string Show(byte[] payload) =>
        payload.Length > 200 ? Encoding.Latin1.GetString(payload, 0, 200) + "…" : Encoding.Latin1.GetString(payload);
}
