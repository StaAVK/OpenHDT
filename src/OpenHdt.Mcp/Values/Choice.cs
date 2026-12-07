using ModelContextProtocol;

namespace OpenHdt.Mcp.Values;

/// <summary>A word of a fixed set (<c>kind</c>, <c>space</c>, <c>bus</c>), ignoring case.</summary>
internal static class Choice
{
    public static T Parse<T>(string? text, string name, params (string Word, T Value)[] choices)
    {
        foreach (var (word, value) in choices)
        {
            if (string.Equals(word, text?.Trim(), StringComparison.OrdinalIgnoreCase))
                return value;
        }

        throw new McpException($"{name}: '{text}' is not one of {string.Join(", ", choices.Select(c => c.Word))}");
    }
}
