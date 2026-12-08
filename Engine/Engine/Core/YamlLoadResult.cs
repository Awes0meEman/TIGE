namespace Engine.Core;

/// <summary>
/// The output of <see cref="YamlLoader"/>: a plain .NET value tree, plus the source location
/// of every mapping, sequence and mapping key in it, for use in diagnostics.
/// </summary>
public sealed class YamlLoadResult
{
    private readonly Dictionary<object, SourceLocation> _nodeLocations = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, Dictionary<string, SourceLocation>> _keyLocations =
        new(ReferenceEqualityComparer.Instance);

    internal YamlLoadResult(string source)
    {
        Source = source;
    }

    /// <summary>The file path or name the YAML was loaded from.</summary>
    public string Source { get; }

    /// <summary>The root value, or null for an empty document.</summary>
    public object? Root { get; internal set; }

    /// <summary>Where a mapping or sequence from this result starts, or null if it is not from this result.</summary>
    public SourceLocation? LocationOf(object node) =>
        _nodeLocations.GetValueOrDefault(node);

    /// <summary>Where a key of a mapping from this result is written, or null if unknown.</summary>
    public SourceLocation? LocationOf(object mapping, string key) =>
        _keyLocations.TryGetValue(mapping, out var keys) ? keys.GetValueOrDefault(key) : null;

    internal void AddNodeLocation(object node, SourceLocation location) =>
        _nodeLocations[node] = location;

    internal void AddKeyLocation(object mapping, string key, SourceLocation location)
    {
        if (!_keyLocations.TryGetValue(mapping, out var keys))
        {
            keys = new Dictionary<string, SourceLocation>(StringComparer.Ordinal);
            _keyLocations[mapping] = keys;
        }

        keys[key] = location;
    }
}
