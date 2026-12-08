namespace Engine.Core;

/// <summary>
/// All runtime state, held as nested string-keyed dictionaries and addressed by dot-path
/// (for example <c>world.entities.e1.x</c>).
/// <para>
/// Values are normalised on write to <c>null</c>, <c>bool</c>, <c>string</c>, <c>long</c>,
/// <c>double</c>, <c>Dictionary&lt;string, object?&gt;</c> or <c>List&lt;object?&gt;</c>, and containers
/// are copied. Containers returned by reads are the live state: treat them as read-only and write
/// through <see cref="Set"/>, <see cref="Add"/> and <see cref="Remove"/> so changes are tracked.
/// </para>
/// <para>
/// Every write records its path, in first-write order, until <see cref="TakeChanges"/> is called.
/// Snapshots and persistence use this to find what changed.
/// </para>
/// </summary>
public sealed class GameState
{
    private readonly Dictionary<string, object?> _root = new(StringComparer.Ordinal);
    private readonly List<string> _changes = [];
    private readonly HashSet<string> _changeSet = new(StringComparer.Ordinal);

    /// <summary>The top-level state map. Treat as read-only.</summary>
    public IReadOnlyDictionary<string, object?> Root => _root;

    /// <summary>Paths written since the last <see cref="TakeChanges"/>, in first-write order, without duplicates.</summary>
    public IReadOnlyList<string> ChangedPaths => _changes;

    /// <summary>Returns the value at <paramref name="path"/>, or null if any segment is missing.</summary>
    public object? Get(string path) =>
        DotPath.TryResolve(_root, DotPath.Split(path), out var value) ? value : null;

    /// <summary>True if <paramref name="path"/> exists, even if its value is null.</summary>
    public bool Has(string path) =>
        DotPath.TryResolve(_root, DotPath.Split(path), out _);

    /// <summary>
    /// Reads a typed value. Returns false if the path is missing or null. Throws
    /// <see cref="InvalidCastException"/> if the value exists but cannot convert to <typeparamref name="T"/>
    /// without loss.
    /// </summary>
    public bool TryGet<T>(string path, out T value)
    {
        var raw = Get(path);
        if (raw is null)
        {
            value = default!;
            return false;
        }

        value = ValueConverter.Convert<T>(raw, $"State path '{path}'");
        return true;
    }

    /// <summary>Reads a typed value, or returns <paramref name="fallback"/> if the path is missing or null.</summary>
    public T GetOrDefault<T>(string path, T fallback) =>
        TryGet<T>(path, out var value) ? value : fallback;

    /// <summary>Reads a list, converting each element. Returns an empty list if the path is missing or null.</summary>
    public IReadOnlyList<T> GetList<T>(string path) =>
        ValueConverter.ConvertList<T>(Get(path), $"State path '{path}'");

    /// <summary>
    /// Writes <paramref name="value"/> at <paramref name="path"/>, creating intermediate maps as needed.
    /// Throws <see cref="InvalidOperationException"/> if an intermediate segment holds a non-map value.
    /// </summary>
    public void Set(string path, object? value)
    {
        var segments = DotPath.Split(path);
        var normalized = StateValue.Normalize(value, path); // Before creating parents, so a bad value changes nothing.
        var parent = GetOrCreateParent(segments, path);
        parent[segments[^1]] = normalized;
        RecordChange(path);
    }

    /// <summary>
    /// Adds <paramref name="value"/> to what is at <paramref name="path"/>:
    /// <list type="bullet">
    /// <item>a list: appends the value</item>
    /// <item>a number, with a number value: sums them (staying a <c>long</c> only if both are whole)</item>
    /// <item>missing or null: stores the value if it is a number, otherwise a new one-element list</item>
    /// </list>
    /// Throws <see cref="InvalidOperationException"/> for any other combination.
    /// </summary>
    public void Add(string path, object? value)
    {
        var segments = DotPath.Split(path);
        var normalized = StateValue.Normalize(value, path);
        var parent = GetOrCreateParent(segments, path);
        var key = segments[^1];
        parent.TryGetValue(key, out var existing);

        parent[key] = (existing, normalized) switch
        {
            (null, long or double) => normalized,
            (null, _) => new List<object?> { normalized },
            (List<object?> list, _) => Append(list, normalized),
            (long a, long b) => checked(a + b),
            (long or double, long or double) => System.Convert.ToDouble(existing) + System.Convert.ToDouble(normalized),
            _ => throw new InvalidOperationException(
                $"Cannot add {ValueConverter.Describe(normalized)} to '{path}', which holds {ValueConverter.Describe(existing)}."),
        };
        RecordChange(path);
    }

    /// <summary>Removes the key at <paramref name="path"/>. Returns false if it did not exist.</summary>
    public bool Remove(string path)
    {
        var segments = DotPath.Split(path);
        if (!DotPath.TryResolve(_root, segments[..^1], out var parent)
            || parent is not Dictionary<string, object?> map
            || !map.Remove(segments[^1]))
        {
            return false;
        }

        RecordChange(path);
        return true;
    }

    /// <summary>Returns the changed paths recorded so far and starts a new, empty record.</summary>
    public IReadOnlyList<string> TakeChanges()
    {
        var changes = _changes.ToArray();
        _changes.Clear();
        _changeSet.Clear();
        return changes;
    }

    private Dictionary<string, object?> GetOrCreateParent(string[] segments, string path)
    {
        var current = _root;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            var segment = segments[i];
            if (!current.TryGetValue(segment, out var next) || next is null)
            {
                var created = new Dictionary<string, object?>(StringComparer.Ordinal);
                current[segment] = created;
                current = created;
            }
            else if (next is Dictionary<string, object?> map)
            {
                current = map;
            }
            else
            {
                var prefix = string.Join('.', segments[..(i + 1)]);
                throw new InvalidOperationException(
                    $"Cannot write '{path}': '{prefix}' holds {ValueConverter.Describe(next)}, not a map.");
            }
        }

        return current;
    }

    private static List<object?> Append(List<object?> list, object? value)
    {
        list.Add(value);
        return list;
    }

    private void RecordChange(string path)
    {
        if (_changeSet.Add(path))
            _changes.Add(path);
    }
}
