namespace Engine.Core;

/// <summary>
/// Checks that content definitions contain their required fields. Only required fields are
/// registered; any other field may appear freely. The engine registers the content types it reads
/// itself (<c>maps</c>, <c>tilesets</c>). Games register their own types with <see cref="Require"/>.
/// </summary>
public sealed class SchemaValidator
{
    private readonly Dictionary<string, List<string>> _required = new(StringComparer.Ordinal);

    public SchemaValidator()
    {
        Require("maps", "id", "name", "tileset", "grid");
        Require("tilesets", "id", "tiles");
    }

    /// <summary>
    /// Adds required fields for a content type. Calling it again for the same type adds to the
    /// existing requirements; it never removes any.
    /// </summary>
    public void Require(string contentType, params string[] fields)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(fields);

        if (!_required.TryGetValue(contentType, out var list))
        {
            list = [];
            _required[contentType] = list;
        }

        foreach (var field in fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(field, nameof(fields));
            if (!list.Contains(field, StringComparer.Ordinal))
                list.Add(field);
        }
    }

    /// <summary>The required fields for a content type, in registration order. Empty if none are registered.</summary>
    public IReadOnlyList<string> RequiredFields(string contentType) =>
        _required.TryGetValue(contentType, out var list) ? list : [];

    /// <summary>
    /// Reports an error for each required field that is missing or null. Returns true if the entry is valid.
    /// </summary>
    public bool Validate(
        string contentType,
        IReadOnlyDictionary<string, object?> entry,
        Diagnostics diagnostics,
        SourceLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var valid = true;
        foreach (var field in RequiredFields(contentType))
        {
            if (entry.GetValueOrDefault(field) is not null)
                continue;

            var id = entry.GetValueOrDefault("id") as string;
            var name = id is null ? $"A {contentType} entry" : $"{contentType} '{id}'";
            diagnostics.Error($"{name} is missing required field '{field}'.", location);
            valid = false;
        }

        return valid;
    }
}
