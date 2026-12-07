namespace OpenHdt.Jtag.Errors;

/// <summary>
/// The one exception every adapter throws for device and transfer failures, so that the layers above catch the same
/// type whatever adapter is plugged in. Adapter specifics (driver status codes and the like) go into the message
/// and <see cref="Exception.InnerException"/>.
/// </summary>
public sealed class JtagAdapterException : Exception
{
    public JtagAdapterException(JtagAdapterError error, string message, Exception? inner = null)
        : base(message, inner)
    {
        Error = error;
    }

    public JtagAdapterError Error { get; }
}
