using System.Net;
using System.Net.Sockets;
using System.Text;
using OpenHdt.Gdb.Rsp;

namespace OpenHdt.Gdb.Tests.Rsp;

/// <summary>Packets over a loopback socket: acknowledgments, a bad checksum, Ctrl-C, the mode without acknowledgments.</summary>
public sealed class RspConnectionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APacket_IsAcknowledgedAndRead()
    {
        var (client, server) = await PairAsync();
        await using var rsp = new RspConnection(server);

        await client.WriteAsync("$qC#b4"u8.ToArray(), Ct);
        var input = await rsp.ReadAsync(Ct);

        Assert.NotNull(input);
        Assert.Equal("qC", Encoding.ASCII.GetString(input.Payload));
        Assert.Equal((byte)'+', await ReadByteAsync(client));
    }

    [Fact]
    public async Task BadChecksum_IsAnsweredWithAMinus_AndNotRead()
    {
        var (client, server) = await PairAsync();
        await using var rsp = new RspConnection(server);

        await client.WriteAsync("$qC#00$g#67"u8.ToArray(), Ct);
        var input = await rsp.ReadAsync(Ct);

        Assert.Equal((byte)'-', await ReadByteAsync(client));
        Assert.Equal("g", Encoding.ASCII.GetString(input!.Payload));
    }

    [Fact]
    public async Task CtrlC_OutsideAPacket_IsAnInterrupt()
    {
        var (client, server) = await PairAsync();
        await using var rsp = new RspConnection(server);

        await client.WriteAsync(new byte[] { 0x03 }, Ct);
        var input = await rsp.ReadAsync(Ct);

        Assert.True(input!.IsInterrupt);
    }

    [Fact]
    public async Task CtrlC_TakenWhileRunning_IsNotReadAgain()
    {
        var (client, server) = await PairAsync();
        await using var rsp = new RspConnection(server);

        await client.WriteAsync(new byte[] { 0x03 }, Ct);
        while (!rsp.TryTakeInterrupt())
            await Task.Delay(5, Ct);

        await client.WriteAsync("$g#67"u8.ToArray(), Ct);
        var input = await rsp.ReadAsync(Ct);

        Assert.False(input!.IsInterrupt);
    }

    [Fact]
    public async Task NoAck_NothingIsAcknowledged()
    {
        var (client, server) = await PairAsync();
        await using var rsp = new RspConnection(server) { NoAck = true };

        await client.WriteAsync("$g#67"u8.ToArray(), Ct);
        await rsp.ReadAsync(Ct);
        await rsp.SendAsync("OK", Ct);

        Assert.Equal("$OK#9a", Encoding.ASCII.GetString(await ReadAsync(client, 6)));
    }

    [Fact]
    public async Task ClientGone_ReadIsNull()
    {
        var (client, server) = await PairAsync();
        await using var rsp = new RspConnection(server);

        await client.DisposeAsync();

        Assert.Null(await rsp.ReadAsync(Ct));
    }

    private static async Task<(NetworkStream Client, NetworkStream Server)> PairAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, Ct);
        var server = await listener.AcceptTcpClientAsync(Ct);
        listener.Stop();

        return (client.GetStream(), server.GetStream());
    }

    private static async Task<byte> ReadByteAsync(Stream stream) => (await ReadAsync(stream, 1))[0];

    private static async Task<byte[]> ReadAsync(Stream stream, int count)
    {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer, Ct);

        return buffer;
    }
}
