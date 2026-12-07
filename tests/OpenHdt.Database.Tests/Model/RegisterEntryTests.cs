using OpenHdt.Database.Model;

namespace OpenHdt.Database.Tests.Model;

public sealed class RegisterEntryTests
{
    private static readonly RegisterEntry Status = new(RegisterSpace.Msr, 0xC001_0000, "DebugStatus", 32, RegisterAccess.ReadWrite,
        null, new FieldSetEntry([new FieldEntry("Sys Manage Mode Active", 2, 2, RegisterAccess.ReadWrite, null, [])]));

    [Fact]
    public void Field_IsFoundByName_CaseAside()
    {
        var field = Status.Field("sys manage MODE active");

        Assert.Equal(2, field.Lo);
    }

    [Fact]
    public void Field_NotThere_IsRefusedWithTheRegisterAndTheName()
    {
        var error = Assert.Throws<KeyNotFoundException>(() => Status.Field("DS_SMM"));

        Assert.Contains("Msr:DebugStatus", error.Message);
        Assert.Contains("DS_SMM", error.Message);
    }

    [Fact]
    public void Field_OfARegisterWithoutFields_IsRefused()
    {
        var plain = new RegisterEntry(RegisterSpace.Gpr, 0x00, "EAX", 32, RegisterAccess.ReadWrite, null, null);

        Assert.Throws<KeyNotFoundException>(() => plain.Field("ANY"));
    }

    [Fact]
    public void ToString_IsSpaceAndName()
    {
        Assert.Equal("Msr:DebugStatus", Status.ToString());
    }
}
