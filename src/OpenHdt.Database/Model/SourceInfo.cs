namespace OpenHdt.Database.Model;

/// <summary>Where the sets came from: the tool, the file and its hash, the converter and when it ran.</summary>
public sealed class SourceInfo
{
    public SourceInfo(string tool, string file, string sha256, string converter, DateTimeOffset convertedAt)
    {
        Tool = tool;
        File = file;
        Sha256 = sha256;
        Converter = converter;
        ConvertedAt = convertedAt;
    }

    // for EF Core when it materializes a row
    private SourceInfo()
    {
    }

    public string Tool { get; private set; } = "";

    public string File { get; private set; } = "";

    public string Sha256 { get; private set; } = "";

    public string Converter { get; private set; } = "";

    public DateTimeOffset ConvertedAt { get; private set; }
}
