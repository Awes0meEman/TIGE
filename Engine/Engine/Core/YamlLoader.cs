using System.Globalization;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Engine.Core;

/// <summary>
/// The only place the engine touches YamlDotNet. Parses YAML into plain .NET values:
/// <list type="bullet">
/// <item>mappings → <c>Dictionary&lt;string, object?&gt;</c> (ordinal keys, source order)</item>
/// <item>sequences → <c>List&lt;object?&gt;</c></item>
/// <item>plain scalars → <c>null</c>, <c>bool</c>, <c>long</c>, <c>double</c> or <c>string</c>
/// (YAML 1.2 core schema)</item>
/// <item>quoted and block (<c>|</c>, <c>&gt;</c>) scalars → <c>string</c>, always</item>
/// </list>
/// Problems are reported to <see cref="Diagnostics"/> with file and line, never thrown.
/// </summary>
public static class YamlLoader
{
    private const string TagStr = "tag:yaml.org,2002:str";
    private const string TagInt = "tag:yaml.org,2002:int";
    private const string TagFloat = "tag:yaml.org,2002:float";
    private const string TagBool = "tag:yaml.org,2002:bool";
    private const string TagNull = "tag:yaml.org,2002:null";

    private static readonly Regex DecimalInt = new(@"^[-+]?[0-9]+$", RegexOptions.CultureInvariant);
    private static readonly Regex HexInt = new(@"^0x[0-9a-fA-F]+$", RegexOptions.CultureInvariant);
    private static readonly Regex OctalInt = new(@"^0o[0-7]+$", RegexOptions.CultureInvariant);
    private static readonly Regex Float = new(
        @"^[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?$", RegexOptions.CultureInvariant);

    /// <summary>Loads a YAML file. Returns null if the file is missing, unreadable or not valid YAML.</summary>
    public static YamlLoadResult? LoadFile(string path, Diagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (!File.Exists(path))
        {
            diagnostics.Error("File not found.", new SourceLocation(path, 0, 0));
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            diagnostics.Error($"Could not read file: {e.Message}", new SourceLocation(path, 0, 0));
            return null;
        }

        return LoadString(text, path, diagnostics);
    }

    /// <summary>
    /// Loads YAML text. <paramref name="sourceName"/> is used in diagnostics (usually a file path).
    /// Returns null if the text is not valid YAML or contains more than one document.
    /// An empty document loads with a null <see cref="YamlLoadResult.Root"/>.
    /// </summary>
    public static YamlLoadResult? LoadString(string yaml, string sourceName, Diagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        ArgumentNullException.ThrowIfNull(sourceName);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException e)
        {
            diagnostics.Error(e.InnerException?.Message ?? e.Message, Location(sourceName, e.Start));
            return null;
        }
        catch (InvalidOperationException e)
        {
            // YamlDotNet's scanner throws this for some malformed input (e.g. an unclosed '['),
            // without a position.
            diagnostics.Error($"Invalid YAML: {e.Message}", new SourceLocation(sourceName, 0, 0));
            return null;
        }

        var result = new YamlLoadResult(sourceName);
        if (stream.Documents.Count == 0)
            return result;

        if (stream.Documents.Count > 1)
        {
            diagnostics.Error(
                $"Expected a single YAML document but found {stream.Documents.Count}.",
                Location(sourceName, stream.Documents[1].RootNode.Start));
            return null;
        }

        var context = new ConversionContext(sourceName, diagnostics, result);
        result.Root = Convert(stream.Documents[0].RootNode, context);
        return result;
    }

    private sealed record ConversionContext(string Source, Diagnostics Diagnostics, YamlLoadResult Result);

    private static object? Convert(YamlNode node, ConversionContext context) => node switch
    {
        YamlMappingNode mapping => ConvertMapping(mapping, context),
        YamlSequenceNode sequence => ConvertSequence(sequence, context),
        YamlScalarNode scalar => ConvertScalar(scalar, context),
        _ => throw new InvalidOperationException($"Unexpected YAML node type {node.GetType().Name}."),
    };

    private static Dictionary<string, object?> ConvertMapping(YamlMappingNode node, ConversionContext context)
    {
        var map = new Dictionary<string, object?>(StringComparer.Ordinal);
        context.Result.AddNodeLocation(map, Location(context.Source, node.Start));

        foreach (var (keyNode, valueNode) in node.Children)
        {
            var keyLocation = Location(context.Source, keyNode.Start);
            if (keyNode is not YamlScalarNode { Value: { } key })
            {
                context.Diagnostics.Error("Mapping keys must be plain strings.", keyLocation);
                continue;
            }

            if (map.ContainsKey(key))
            {
                context.Diagnostics.Error($"Duplicate key '{key}'.", keyLocation);
                continue;
            }

            map[key] = Convert(valueNode, context);
            context.Result.AddKeyLocation(map, key, keyLocation);
        }

        return map;
    }

    private static List<object?> ConvertSequence(YamlSequenceNode node, ConversionContext context)
    {
        var list = new List<object?>(node.Children.Count);
        context.Result.AddNodeLocation(list, Location(context.Source, node.Start));
        foreach (var child in node.Children)
            list.Add(Convert(child, context));
        return list;
    }

    private static object? ConvertScalar(YamlScalarNode node, ConversionContext context)
    {
        var text = node.Value ?? string.Empty;

        if (!node.Tag.IsEmpty)
            return ConvertTagged(node, text, context);

        // Quoted and block scalars are always strings; only plain scalars are typed.
        if (node.Style is not ScalarStyle.Plain)
            return text;

        return ResolvePlain(text);
    }

    private static object? ConvertTagged(YamlScalarNode node, string text, ConversionContext context)
    {
        var tag = node.Tag.Value;
        if (tag == TagStr)
            return text;

        var resolved = node.Style is ScalarStyle.Plain ? ResolvePlain(text) : text;
        var matches = tag switch
        {
            TagNull => resolved is null,
            TagBool => resolved is bool,
            TagInt => resolved is long,
            TagFloat => resolved is double or long,
            _ => (bool?)null,
        };

        if (matches is null)
        {
            context.Diagnostics.Warning(
                $"Unsupported tag '{tag}'; value treated as a string.", Location(context.Source, node.Start));
            return text;
        }

        if (matches == false)
        {
            context.Diagnostics.Error(
                $"Value '{text}' does not match tag '{tag}'.", Location(context.Source, node.Start));
            return text;
        }

        return tag == TagFloat && resolved is long l ? (double)l : resolved;
    }

    private static object? ResolvePlain(string text)
    {
        switch (text)
        {
            case "" or "~" or "null" or "Null" or "NULL":
                return null;
            case "true" or "True" or "TRUE":
                return true;
            case "false" or "False" or "FALSE":
                return false;
            case ".inf" or ".Inf" or ".INF" or "+.inf" or "+.Inf" or "+.INF":
                return double.PositiveInfinity;
            case "-.inf" or "-.Inf" or "-.INF":
                return double.NegativeInfinity;
            case ".nan" or ".NaN" or ".NAN":
                return double.NaN;
        }

        if (DecimalInt.IsMatch(text))
        {
            // Integers too large for a long fall back to double rather than failing.
            // Cast to object: otherwise the conditional's type is double and every integer becomes one.
            return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l)
                ? (object)l
                : double.Parse(text, CultureInfo.InvariantCulture);
        }

        if (HexInt.IsMatch(text) && TryParseBase(text[2..], 16, out var hex))
            return hex;

        if (OctalInt.IsMatch(text) && TryParseBase(text[2..], 8, out var octal))
            return octal;

        if (Float.IsMatch(text))
            return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

        return text;
    }

    private static bool TryParseBase(string digits, int radix, out long value)
    {
        try
        {
            value = System.Convert.ToInt64(digits, radix);
            return value >= 0; // Reject values that wrapped past long.MaxValue.
        }
        catch (OverflowException)
        {
            value = 0;
            return false;
        }
    }

    private static SourceLocation Location(string source, Mark mark) =>
        new(source, (int)mark.Line, (int)mark.Column);
}
