using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace RepeatRepeatLearn.Core.Loading;

// Every file format is first read into the same plain tree:
//   object    -> Dictionary<string, object?> (keys compared case-insensitively)
//   list      -> List<object?>
//   value     -> string
//   nothing   -> null
// PackMapper then turns that tree into questions, so the rules and the error
// messages are identical whatever format the author picked.

internal static class Tree
{
    public static Dictionary<string, object?> NewObject() => new(StringComparer.OrdinalIgnoreCase);
}

internal static class JsonTree
{
    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static object? Read(string content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content, Options);
            return Convert(doc.RootElement);
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is { } line ? $" (line {line + 1}, position {ex.BytePositionInLine + 1})" : "";
            throw new FormatException($"Invalid JSON{where}: {FirstSentence(ex.Message)}", ex);
        }
    }

    private static object? Convert(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => ConvertObject(e),
        JsonValueKind.Array => e.EnumerateArray().Select(Convert).ToList(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => e.GetRawText(),
        _ => null,
    };

    private static Dictionary<string, object?> ConvertObject(JsonElement e)
    {
        var obj = Tree.NewObject();
        foreach (var p in e.EnumerateObject())
            obj[p.Name] = Convert(p.Value);
        return obj;
    }

    private static string FirstSentence(string message)
    {
        var cut = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
        return cut > 0 ? message[..cut].TrimEnd() : message;
    }
}

internal static class YamlTree
{
    public static object? Read(string content)
    {
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(content));
            return stream.Documents.Count == 0 ? null : Convert(stream.Documents[0].RootNode);
        }
        catch (YamlException ex)
        {
            var message = ex.InnerException is YamlException inner ? inner.Message : ex.Message;
            throw new FormatException($"Invalid YAML (line {ex.Start.Line}, column {ex.Start.Column}): {message}", ex);
        }
    }

    private static object? Convert(YamlNode node) => node switch
    {
        YamlMappingNode map => ConvertMap(map),
        YamlSequenceNode seq => seq.Children.Select(Convert).ToList(),
        YamlScalarNode scalar => IsNull(scalar) ? null : scalar.Value,
        _ => null,
    };

    private static Dictionary<string, object?> ConvertMap(YamlMappingNode map)
    {
        var obj = Tree.NewObject();
        foreach (var (key, value) in map.Children)
        {
            var name = (key as YamlScalarNode)?.Value
                ?? throw new FormatException($"Invalid YAML (line {key.Start.Line}): keys must be plain text.");
            obj[name] = Convert(value);
        }
        return obj;
    }

    private static bool IsNull(YamlScalarNode s) =>
        s.Style == ScalarStyle.Plain && s.Value is null or "" or "~" or "null" or "Null" or "NULL";
}

internal static class XmlTree
{
    // Repeated singular elements are collected into a list under the plural name,
    // e.g. <option>..</option><option>..</option> becomes "options": [..].
    private static readonly Dictionary<string, string> Plurals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["question"] = "questions",
        ["option"] = "options",
        ["choice"] = "options",
        ["answer"] = "answers",
        ["pair"] = "pairs",
    };

    private static readonly HashSet<string> PluralNames = new(Plurals.Values, StringComparer.OrdinalIgnoreCase);

    public static object? Read(string content)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
        };

        try
        {
            using var reader = XmlReader.Create(new StringReader(content), settings);
            var doc = XDocument.Load(reader, LoadOptions.SetLineInfo);
            return doc.Root is null ? null : Convert(doc.Root);
        }
        catch (XmlException ex)
        {
            throw new FormatException($"Invalid XML (line {ex.LineNumber}, position {ex.LinePosition}): {ex.Message}", ex);
        }
    }

    private static object? Convert(XElement e)
    {
        var attributes = e.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None).ToList();
        var children = e.Elements().ToList();

        if (attributes.Count == 0 && children.Count == 0)
            return Text.Dedent(e.Value);

        var obj = Tree.NewObject();
        foreach (var a in attributes)
            obj[a.Name.LocalName] = a.Value;

        if (children.Count == 0)
        {
            var text = Text.Dedent(e.Value);
            if (text.Length > 0)
                obj["text"] = text;
            return obj;
        }

        foreach (var child in children)
        {
            var name = child.Name.LocalName;
            if (Plurals.TryGetValue(name, out var plural))
            {
                ListAt(obj, plural).Add(Convert(child));
            }
            else if (PluralNames.Contains(name))
            {
                // A wrapper such as <options><option/>..</options>
                var list = ListAt(obj, name);
                if (child.HasElements)
                    list.AddRange(child.Elements().Select(Convert));
                else
                    list.Add(Convert(child));
            }
            else if (obj.TryGetValue(name, out var existing))
            {
                if (existing is List<object?> l)
                    l.Add(Convert(child));
                else
                    obj[name] = new List<object?> { existing, Convert(child) };
            }
            else
            {
                obj[name] = Convert(child);
            }
        }

        return obj;
    }

    private static List<object?> ListAt(Dictionary<string, object?> obj, string key)
    {
        if (obj.TryGetValue(key, out var value) && value is List<object?> list)
            return list;
        list = value is null ? [] : [value];
        obj[key] = list;
        return list;
    }
}

internal static class Text
{
    /// <summary>
    /// Trims blank lines at both ends and removes the indentation common to all lines,
    /// so indented XML text reads the same as a YAML block.
    /// </summary>
    public static string Dedent(string s)
    {
        var lines = s.Replace("\r\n", "\n").Split('\n');
        var start = 0;
        var end = lines.Length;
        while (start < end && string.IsNullOrWhiteSpace(lines[start])) start++;
        while (end > start && string.IsNullOrWhiteSpace(lines[end - 1])) end--;
        if (start == end)
            return "";

        var slice = lines[start..end];
        var indent = slice.Where(l => !string.IsNullOrWhiteSpace(l))
                          .Min(l => l.Length - l.TrimStart().Length);
        return string.Join("\n", slice.Select(l => (l.Length >= indent ? l[indent..] : l.TrimStart()).TrimEnd()));
    }
}
