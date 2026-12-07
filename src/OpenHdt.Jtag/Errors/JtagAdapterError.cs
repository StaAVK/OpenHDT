namespace OpenHdt.Jtag.Errors;

/// <summary>What went wrong in an adapter, independent of the adapter kind.</summary>
public enum JtagAdapterError
{
    /// <summary>Device not found, driver missing, or the device does not answer when opened.</summary>
    OpenFailed,

    /// <summary>The device did not answer in time.</summary>
    IoTimeout,

    /// <summary>A transfer failed.</summary>
    IoFailed,

    /// <summary>The operation needs an open adapter.</summary>
    NotOpen,

    /// <summary>Another process holds the adapter and did not give it up in time.</summary>
    Busy,
}
