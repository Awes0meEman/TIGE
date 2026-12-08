namespace Engine.Core;

/// <summary>
/// One content definition (one entry of a content file), wrapping its fields as a dynamic,
/// read-only dictionary. Any field written in YAML is available here with no C# changes.
/// </summary>
public sealed class Definition
{
    public Definition(string type, string id, IReadOnlyDictionary<string, object?> data, SourceLocation? source = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(data);
        Type = type;
        Id = id;
        Data = data;
        Source = source;
    }

    /// <summary>The content type this definition belongs to, e.g. <c>tilesets</c>.</summary>
    public string Type { get; }

    public string Id { get; }

    /// <summary>All fields, including <c>id</c>. Treat as read-only, including nested maps and lists.</summary>
    public IReadOnlyDictionary<string, object?> Data { get; }

    /// <summary>Where the definition was written, if it was loaded from a file.</summary>
    public SourceLocation? Source { get; }

    /// <summary>True if the top-level field exists, even if its value is null.</summary>
    public bool Has(string key) => Data.ContainsKey(key);

    /// <summary>True if the dot-path exists, even if its value is null.</summary>
    public bool HasPath(string path) => DotPath.TryResolve(Data, DotPath.Split(path), out _);

    /// <summary>
    /// Reads a top-level field. Throws <see cref="KeyNotFoundException"/> if it is missing or null, and
    /// <see cref="InvalidCastException"/> if it cannot convert to <typeparamref name="T"/> without loss.
    /// </summary>
    public T Get<T>(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Data.TryGetValue(key, out var value) && value is not null
            ? ValueConverter.Convert<T>(value, Describe(key))
            : throw new KeyNotFoundException($"{Describe(key)} is missing.");
    }

    /// <summary>Reads a nested field by dot-path. Throws like <see cref="Get{T}"/>.</summary>
    public T GetPath<T>(string path) =>
        DotPath.TryResolve(Data, DotPath.Split(path), out var value) && value is not null
            ? ValueConverter.Convert<T>(value, Describe(path))
            : throw new KeyNotFoundException($"{Describe(path)} is missing.");

    /// <summary>Reads a top-level field. Returns false if it is missing or null; throws if it cannot convert.</summary>
    public bool TryGet<T>(string key, out T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        Data.TryGetValue(key, out var raw);
        return TryConvert(raw, key, out value);
    }

    /// <summary>Reads a nested field by dot-path. Returns false if it is missing or null; throws if it cannot convert.</summary>
    public bool TryGetPath<T>(string path, out T value)
    {
        DotPath.TryResolve(Data, DotPath.Split(path), out var raw);
        return TryConvert(raw, path, out value);
    }

    /// <summary>Reads a list field, converting each element. Returns an empty list if the field is missing or null.</summary>
    public IReadOnlyList<T> GetList<T>(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ValueConverter.ConvertList<T>(Data.GetValueOrDefault(key), Describe(key));
    }

    public override string ToString() => $"{Type}/{Id}";

    private bool TryConvert<T>(object? raw, string key, out T value)
    {
        if (raw is null)
        {
            value = default!;
            return false;
        }

        value = ValueConverter.Convert<T>(raw, Describe(key));
        return true;
    }

    private string Describe(string key) => $"Field '{key}' of {Type} '{Id}'";
}
