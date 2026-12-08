namespace Engine.Core;

/// <summary>
/// Normalises values before they enter <see cref="GameState"/>, so state only ever holds the same
/// plain types <see cref="YamlLoader"/> produces: <c>null</c>, <c>bool</c>, <c>string</c>, <c>long</c>,
/// <c>double</c>, <c>Dictionary&lt;string, object?&gt;</c> and <c>List&lt;object?&gt;</c>.
/// Containers are deep-copied, so later changes to the caller's objects never leak into state
/// (and never bypass change tracking). Keeping state to these types also keeps it serialisable.
/// </summary>
internal static class StateValue
{
    public static object? Normalize(object? value, string path) => value switch
    {
        null or bool or string => value,
        sbyte or byte or short or ushort or int or uint or long => System.Convert.ToInt64(value),
        ulong u => u <= long.MaxValue
            ? (long)u
            : throw new ArgumentException($"Value {u} for '{path}' does not fit in a long.", nameof(value)),
        float or double or decimal => System.Convert.ToDouble(value),
        IReadOnlyDictionary<string, object?> map => NormalizeMap(map, path),
        IDictionary<string, object?> map => NormalizeMap(map, path),
        System.Collections.IEnumerable list => NormalizeList(list, path),
        _ => throw new ArgumentException(
            $"Value for '{path}' has unsupported type {value.GetType().Name}. " +
            "State values must be null, bool, string, numbers, string-keyed maps or lists.", nameof(value)),
    };

    private static Dictionary<string, object?> NormalizeMap(
        IEnumerable<KeyValuePair<string, object?>> map, string path)
    {
        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, item) in map)
            copy[key] = Normalize(item, $"{path}.{key}");
        return copy;
    }

    private static List<object?> NormalizeList(System.Collections.IEnumerable list, string path)
    {
        var copy = new List<object?>();
        foreach (var item in list)
            copy.Add(Normalize(item, $"{path}[{copy.Count}]"));
        return copy;
    }
}
