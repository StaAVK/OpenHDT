using OpenHdt.Session.Pci;

namespace OpenHdt.Session.Tests.Pci;

/// <summary>PCI configuration space through CF8/CFC: CF8 saved, checked after the first address is written, put back.</summary>
public sealed class PciTests
{
    private const uint Before = 0x8000_F840;

    private static readonly PciAddress NorthBridge = new(0, 0, 0);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Read_Dword_RestoresCf8()
    {
        var (rig, pci) = await OpenAsync();
        var bytes = pci.Add(0, 0, 0);

        var value = await rig.Session.Pci.ReadAsync(NorthBridge, 0, 4, Ct);

        Assert.Equal(bytes[..4], value);
        Assert.Equal(Before, pci.Cf8);
        Assert.Equal(["in CF8 4", "out CF8 4 80000000", "in CF8 4", "in CFC 4", $"out CF8 4 {Before:X}"], pci.Log);
        Assert.Empty(rig.Model.Violations);
    }

    // the covering dwords are read, CF8 checked at the first only
    [Fact]
    public async Task Read_AnyRange_TheCoveringDwordsCut()
    {
        var (rig, pci) = await OpenAsync();
        var bytes = pci.Add(0, 1, 1);

        var range = await rig.Session.Pci.ReadAsync(new PciAddress(0, 1, 1), 0x03, 6, Ct);

        Assert.Equal(bytes[0x03..0x09], range);
        Assert.Equal(
            [
                "in CF8 4", "out CF8 4 80000900", "in CF8 4", "in CFC 4", "out CF8 4 80000904", "in CFC 4",
                "out CF8 4 80000908", "in CFC 4", $"out CF8 4 {Before:X}",
            ], pci.Log);
    }

    [Fact]
    public async Task Read_256Bytes_TheWholeSpace()
    {
        var (rig, pci) = await OpenAsync();
        var bytes = pci.Add(2, 3, 4);

        var config = await rig.Session.Pci.ReadAsync(new PciAddress(2, 3, 4), 0, 256, Ct);

        Assert.Equal(bytes, config);
        Assert.Equal(Before, pci.Cf8);
    }

    [Fact]
    public async Task Write_Word_ThenCf8Back()
    {
        var (rig, pci) = await OpenAsync();
        var bytes = pci.Add(0, 0x1E, 0);

        await rig.Session.Pci.WriteAsync(new PciAddress(0, 0x1E, 0), 0x04, new byte[] { 0x07, 0x01 }, Ct);

        Assert.Equal(0x0107, BitConverter.ToUInt16(bytes, 0x04));
        Assert.Contains("out CFC 2 107", pci.Log);
        Assert.Equal(Before, pci.Cf8);
    }

    // Status at +06 clears a bit written with one: a byte outside the data must never be written back
    [Fact]
    public async Task Write_Unaligned_AlignedAccesses_NoByteOutside()
    {
        var (rig, pci) = await OpenAsync();
        var bytes = pci.Add(0, 0x1E, 0);
        var before = bytes.ToArray();

        await rig.Session.Pci.WriteAsync(new PciAddress(0, 0x1E, 0), 0x05, new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66 }, Ct);

        Assert.Equal(new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66 }, bytes[0x05..0x0B]);
        Assert.Equal(before[..0x05], bytes[..0x05]);
        Assert.Equal(before[0x0B..], bytes[0x0B..]);
        Assert.Equal(["out CFD 1 11", "out CFE 2 3322", "out CFC 2 5544", "out CFE 1 66"],
            pci.Log.Where(l => l.StartsWith("out CF", StringComparison.Ordinal) && !l.StartsWith("out CF8", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Cf8DoesNotTake_Refused()
    {
        var (rig, pci) = await OpenAsync();
        pci.Add(0, 0, 0);
        pci.Cf8Stuck = true;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Session.Pci.ReadAsync(NorthBridge, 0, 4, Ct));

        Assert.Contains("CF8", error.Message);
        Assert.DoesNotContain(pci.Log, l => l.StartsWith("in CFC", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteThatSwallowsCf8_Refused_AfterTheWrite()
    {
        var (rig, pci) = await OpenAsync();
        var bytes = pci.Add(0, 0x1E, 0);
        pci.SwallowOnDataWrite = true;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await rig.Session.Pci.WriteAsync(new PciAddress(0, 0x1E, 0), 0x1C, new byte[2], Ct));

        Assert.Contains("was made", error.Message);
        Assert.Equal(0, BitConverter.ToUInt16(bytes, 0x1C));
    }

    [Theory]
    [InlineData(0, 32, 0, 0, 4)]
    [InlineData(0, 0, 8, 0, 4)]
    [InlineData(256, 0, 0, 0, 4)]
    [InlineData(0, 0, 0, -1, 4)]
    [InlineData(0, 0, 0, 0x100, 1)]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(0, 0, 0, 0xFE, 3)]
    public async Task Bad_AreRefused(int bus, int device, int function, int start, int length)
    {
        var (rig, pci) = await OpenAsync();
        var at = new PciAddress(bus, device, function);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await rig.Session.Pci.ReadAsync(at, start, length, Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await rig.Session.Pci.WriteAsync(at, start, new byte[length], Ct));
        Assert.Empty(pci.Log);
    }

    private static async Task<(SessionRig Rig, PciModel Pci)> OpenAsync()
    {
        var rig = await SessionRig.OpenAsync();

        return (rig, new PciModel(rig.Model, Before));
    }
}
