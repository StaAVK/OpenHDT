namespace OpenHdt.Hdt.Operations;

/// <summary>SRB numbers the commands of HDT themselves use: the same on K7 and K8 [H].</summary>
public static class HdtSrb
{
    /// <summary>HDT_DATA_HI, the high half of an MSR: READ_MSR leaves it here, WRITE_MSR takes it from here.</summary>
    public const uint MsrHigh = 0x24C;
}
