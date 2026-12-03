using System.Text;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Barbarian.Core;

internal sealed class ManifestDocument(string path, byte[] bytes, string text, Encoding encoding, int preambleLength,
    YamlMappingNode root)
{
    internal string Path { get; } = path;
    internal byte[] Bytes { get; } = bytes;
    internal string Text { get; } = text;
    internal YamlMappingNode Root { get; } = root;

    internal static string GetPath(string worktreeRoot) =>
        System.IO.Path.Combine(System.IO.Path.GetFullPath(worktreeRoot), "suite.yaml");

    internal static ManifestDocument Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var encoding = DetectEncoding(bytes);
        var preambleLength = encoding.GetPreamble().Length;
        var text = encoding.GetString(bytes, preambleLength, bytes.Length - preambleLength);
        var stream = new YamlStream();
        using var reader = new StringReader(text);
        stream.Load(reader);
        if (stream.Documents.Count != 1 || stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            throw new InvalidDataException("suite.yaml must have one YAML document with a root mapping.");
        }

        return new ManifestDocument(path, bytes, text, encoding, preambleLength, root);
    }

    internal byte[] Encode(string replacement)
    {
        var bytes = new byte[preambleLength + encoding.GetByteCount(replacement)];
        Bytes.AsSpan(0, preambleLength).CopyTo(bytes);
        encoding.GetBytes(replacement, bytes.AsSpan(preambleLength));
        return bytes;
    }

    internal static bool IsReadError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or YamlException;

    internal static YamlNode? Get(YamlMappingNode mapping, string name) =>
        mapping.Children.TryGetValue(new YamlScalarNode(name), out var node) ? node : null;

    internal static string? ScalarText(YamlNode? node)
    {
        if (node is not YamlScalarNode { Value: string value } scalar || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return scalar.Style == ScalarStyle.Plain &&
               (value == "~" || string.Equals(value, "null", StringComparison.OrdinalIgnoreCase))
            ? null
            : value;
    }

    private static Encoding DetectEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("\uFEFF"u8))
        {
            return new UTF8Encoding(true, true);
        }

        if (bytes.StartsWith(new byte[] { 0xFF, 0xFE, 0x00, 0x00 }))
        {
            return new UTF32Encoding(false, true, true);
        }

        if (bytes.StartsWith(new byte[] { 0x00, 0x00, 0xFE, 0xFF }))
        {
            return new UTF32Encoding(true, true, true);
        }

        if (bytes.StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            return new UnicodeEncoding(false, true, true);
        }

        if (bytes.StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            return new UnicodeEncoding(true, true, true);
        }

        return new UTF8Encoding(false, true);
    }
}
