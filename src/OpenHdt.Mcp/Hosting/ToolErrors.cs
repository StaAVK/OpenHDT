using ModelContextProtocol;
using OpenHdt.Hdt.Errors;
using OpenHdt.Jtag.Errors;
using OpenHdt.Session.Memory;

namespace OpenHdt.Mcp.Hosting;

/// <summary>
/// Exceptions of the session as tool errors: the model sees the message. The SDK hides the message of any
/// exception but <see cref="McpException"/>, so every one is turned into it.
/// </summary>
internal static class ToolErrors
{
    /// <summary>The tool error for <paramref name="e"/>, or null when it goes as it is: a cancellation, a tool error.</summary>
    public static McpException? Translate(Exception e) => e switch
    {
        OperationCanceledException or McpException => null,
        HdtException { Error: HdtError.NotInHdt } hdt => new McpException($"{hdt.Message} (halt first)", hdt),
        HdtException hdt => new McpException($"{hdt.Error}: {hdt.Message}", hdt),
        JtagAdapterException or PageNotPresentException or KeyNotFoundException or InvalidOperationException
            or NotSupportedException or ArgumentException or FormatException => new McpException(e.Message, e),
        _ => Unexpected(e),
    };

    private static McpException Unexpected(Exception e)
    {
        Console.Error.WriteLine(e);

        return new McpException($"{e.GetType().Name}: {e.Message}", e);
    }
}
