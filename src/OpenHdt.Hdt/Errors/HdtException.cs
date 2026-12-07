namespace OpenHdt.Hdt.Errors;

/// <summary>A protocol failure of the HDT layer. Adapter failures stay <c>JtagAdapterException</c>.</summary>
public sealed class HdtException : Exception
{
    public HdtException(HdtError error, string message, Exception? inner = null)
        : base(message, inner)
    {
        Error = error;
    }

    public HdtError Error { get; }
}
