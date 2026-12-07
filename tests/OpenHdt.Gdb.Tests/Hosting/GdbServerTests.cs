using System.Net;
using System.Net.Sockets;
using System.Text;
using OpenHdt.Gdb.Hosting;
using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Rsp;
using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Gdb.Tests.Hosting;

/// <summary>The server on a loopback socket over the model: the session of a client, its end, a second client.</summary>
public sealed class GdbServerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connect_HaltsTheCpu_AnswersPackets_DetachLetsItRun()
    {
        var rig = new GdbRig(startHalted: false);
        await using var server = await ServerAsync(rig);
        using var client = await server.ConnectAsync();

        Assert.Equal("T05thread:1;", await AskAsync(client, "?"));
        Assert.True(rig.Model.IsHalted);
        Assert.Equal("OK", await AskAsync(client, "Z1,3000,1"));

        Assert.Equal("OK", await AskAsync(client, "D"));
        await WaitAsync(() => !rig.Model.IsHalted);

        Assert.Equal(0UL, rig.Core.Srb.GetValueOrDefault(0x006u) & 3);
    }

    [Fact]
    public async Task CtrlC_WhileRunning_IsT02()
    {
        var rig = new GdbRig();
        await using var server = await ServerAsync(rig);
        using var client = await server.ConnectAsync();
        await AskAsync(client, "?");

        await SendAsync(client, "c");
        await WaitAsync(() => !rig.Model.IsHalted);
        await client.GetStream().WriteAsync(new byte[] { 0x03 }, Ct);

        Assert.Equal("T02thread:1;", await ReadReplyAsync(client));
        Assert.True(rig.Model.IsHalted);
    }

    [Fact]
    public async Task ASecondClient_IsClosed_WhileTheFirstIsConnected()
    {
        var rig = new GdbRig();
        await using var server = await ServerAsync(rig);
        using var first = await server.ConnectAsync();
        await AskAsync(first, "?");

        using var second = await server.ConnectAsync();
        var buffer = new byte[1];
        int read = await second.GetStream().ReadAsync(buffer, Ct);

        Assert.Equal(0, read);
        Assert.Equal("T05thread:1;", await AskAsync(first, "?"));
    }

    [Fact]
    public async Task Kill_TheCpuStaysHalted()
    {
        var rig = new GdbRig(startHalted: false);
        await using var server = await ServerAsync(rig);
        using var client = await server.ConnectAsync();
        await AskAsync(client, "?");

        await SendAsync(client, "k");
        var buffer = new byte[16];
        while (await client.GetStream().ReadAsync(buffer, Ct) > 0)
        {
        }

        Assert.True(rig.Model.IsHalted);
    }

    // auto: x86-64 on a K8 whose core 0 is in long mode, i386 outside it
    [Theory]
    [InlineData(true, "<architecture>i386:x86-64</architecture>")]
    [InlineData(false, "<architecture>i8086</architecture>")]
    public async Task Auto_ByTheModeOfCore0(bool longMode, string architecture)
    {
        var rig = new GdbRig(cores: 2);
        if (longMode)
            rig.LongMode(0xFFFF_FFFF_B240_0083);

        await using var server = await ServerAsync(rig);
        using var client = await server.ConnectAsync();

        string reply = await AskAsync(client, "qXfer:features:read:target.xml:0,3000");

        Assert.Contains(architecture, reply, StringComparison.Ordinal);
        Assert.Contains(rig.Log, line => line.EndsWith(longMode ? "target x86-64" : "target i386", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Auto_OnK7_I386()
    {
        var rig = new GdbRig();
        await using var server = await ServerAsync(rig);
        using var client = await server.ConnectAsync();

        Assert.Contains("<architecture>i8086</architecture>", await AskAsync(client, "qXfer:features:read:target.xml:0,3000"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task X64OnK7_TheClientIsClosed_TheCpuRunsOn()
    {
        var rig = new GdbRig(startHalted: false);
        await using var server = await ServerAsync(rig, GdbArchitecture.X64);
        using var client = await server.ConnectAsync();

        var buffer = new byte[16];
        while (await client.GetStream().ReadAsync(buffer, Ct) > 0)
        {
        }

        Assert.False(rig.Model.IsHalted);
        Assert.Contains(rig.Log, line => line.Contains("--arch x86-64", StringComparison.Ordinal));
    }

    [Fact]
    public async Task X64OnK8_OutsideLongModeToo()
    {
        var rig = new GdbRig(cores: 2);
        await using var server = await ServerAsync(rig, GdbArchitecture.X64);
        using var client = await server.ConnectAsync();

        Assert.Contains("<architecture>i386:x86-64</architecture>", await AskAsync(client, "qXfer:features:read:target.xml:0,3000"),
            StringComparison.Ordinal);
    }

    private static async Task<RunningServer> ServerAsync(GdbRig rig, GdbArchitecture architecture = GdbArchitecture.Auto)
    {
        var server = new GdbServer(rig.Options, new IPEndPoint(IPAddress.Loopback, 0), trace: false, rig.Log.Add,
            architecture: architecture);
        server.Start();
        var stop = new CancellationTokenSource();

        return new RunningServer(server, server.RunAsync(stop.Token), stop);
    }

    private static async Task SendAsync(TcpClient client, string packet) =>
        await client.GetStream().WriteAsync(RspFrame.Encode(packet), Ct);

    private static async Task<string> AskAsync(TcpClient client, string packet)
    {
        await SendAsync(client, packet);

        return await ReadReplyAsync(client);
    }

    // + of the server first, then $reply#cs, acknowledged by the client
    private static async Task<string> ReadReplyAsync(TcpClient client)
    {
        var stream = client.GetStream();
        var reply = new List<byte>();
        var one = new byte[1];
        bool inPacket = false;
        while (true)
        {
            await stream.ReadExactlyAsync(one, Ct);
            if (!inPacket)
            {
                inPacket = one[0] == (byte)'$';

                continue;
            }

            if (one[0] == (byte)'#')
                break;

            reply.Add(one[0]);
        }

        await stream.ReadExactlyAsync(new byte[2], Ct);
        await stream.WriteAsync("+"u8.ToArray(), Ct);

        return Encoding.Latin1.GetString(RspFrame.Unescape(reply.ToArray()));
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++)
            await Task.Delay(10, Ct);

        Assert.True(condition());
    }

    private sealed record RunningServer(GdbServer Server, Task Run, CancellationTokenSource Stop) : IAsyncDisposable
    {
        public async Task<TcpClient> ConnectAsync()
        {
            var client = new TcpClient();
            await client.ConnectAsync(Server.LocalEndpoint, Ct);

            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await Stop.CancelAsync();
            await Run;
            Stop.Dispose();
        }
    }
}
