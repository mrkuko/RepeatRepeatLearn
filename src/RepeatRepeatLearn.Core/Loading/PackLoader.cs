using System.Text;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Loading;

public enum PackFormat { Json, Yaml, Xml }

/// <summary>A question file could not be read; <see cref="Exception.Message"/> is meant for the user.</summary>
public sealed class PackLoadException(string sourceName, string message, Exception? inner = null)
    : Exception($"{sourceName}: {message}", inner)
{
    public string SourceName { get; } = sourceName;
}

/// <summary>Reads question packs from JSON, YAML or XML (.xml / .xaml) files.</summary>
public static class PackLoader
{
    /// <summary>File extensions the loader understands, with the leading dot.</summary>
    public static IReadOnlyList<string> SupportedExtensions { get; } = [".json", ".yaml", ".yml", ".xml", ".xaml"];

    /// <summary>The format implied by a file name's extension, or null if it is not one we know.</summary>
    public static PackFormat? FormatFromFileName(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".json" => PackFormat.Json,
            ".yaml" or ".yml" => PackFormat.Yaml,
            ".xml" or ".xaml" => PackFormat.Xml,
            _ => null,
        };

    /// <summary>Uses the extension when known, otherwise looks at the first character.</summary>
    public static PackFormat DetectFormat(string fileName, string content)
    {
        if (FormatFromFileName(fileName) is { } known)
            return known;

        var first = content.TrimStart('﻿', ' ', '\t', '\r', '\n').FirstOrDefault();
        return first switch
        {
            '<' => PackFormat.Xml,
            '{' or '[' => PackFormat.Json,
            _ => PackFormat.Yaml,
        };
    }

    public static QuestionPack Parse(string content, string fileName) =>
        Parse(content, DetectFormat(fileName, content), fileName);

    public static QuestionPack Parse(string content, PackFormat format, string sourceName)
    {
        try
        {
            var tree = format switch
            {
                PackFormat.Json => JsonTree.Read(content),
                PackFormat.Yaml => YamlTree.Read(content),
                PackFormat.Xml => XmlTree.Read(content),
                _ => throw new ArgumentOutOfRangeException(nameof(format)),
            };
            return new PackMapper(sourceName).Map(tree);
        }
        catch (FormatException ex)
        {
            throw new PackLoadException(sourceName, ex.Message, ex);
        }
    }

    public static async Task<QuestionPack> LoadAsync(Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var content = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        return Parse(content, fileName);
    }

    public static QuestionPack LoadFile(string path) =>
        Parse(File.ReadAllText(path), Path.GetFileName(path));
}
