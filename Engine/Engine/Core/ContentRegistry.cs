namespace Engine.Core;

/// <summary>
/// Holds every content definition, grouped by content type (for example <c>tilesets</c>) and keyed by id.
/// <para>
/// Loading never throws for bad content. Each problem goes to <see cref="Diagnostics"/>, the bad entry is
/// skipped, and loading carries on, so one run reports every problem. Call
/// <see cref="Core.Diagnostics.ThrowIfErrors"/> once everything is loaded.
/// </para>
/// <para>
/// A content type may be loaded from several files or directories. Ids must be unique within a type
/// across all of them. Definitions keep their load order, and directories load in ordinal path order,
/// so iteration is deterministic.
/// </para>
/// </summary>
public sealed class ContentRegistry
{
    private readonly SchemaValidator _validator;
    private readonly Diagnostics _diagnostics;
    private readonly Dictionary<string, Dictionary<string, Definition>> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Definition>> _ordered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, object?>> _meta = new(StringComparer.Ordinal);
    private readonly List<string> _types = [];

    public ContentRegistry(SchemaValidator validator, Diagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(diagnostics);
        _validator = validator;
        _diagnostics = diagnostics;
    }

    /// <summary>Content types that have been loaded, in first-load order.</summary>
    public IReadOnlyList<string> ContentTypes => _types;

    /// <summary>Loads a file whose root is a list of definitions.</summary>
    public void LoadList(string contentType, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        var yaml = YamlLoader.LoadFile(path, _diagnostics);
        if (yaml is null)
            return;

        EnsureType(contentType);
        switch (yaml.Root)
        {
            case null:
                return; // An empty file defines nothing.
            case List<object?> entries:
                AddEntries(contentType, entries, yaml);
                return;
            default:
                _diagnostics.Error(
                    $"Expected a list of {contentType} definitions at the top level.",
                    yaml.LocationOf(yaml.Root) ?? new SourceLocation(path, 0, 0));
                return;
        }
    }

    /// <summary>
    /// Loads every <c>.yaml</c> and <c>.yml</c> file under <paramref name="directory"/> (recursively)
    /// as list files of one content type, in ordinal order of their relative paths.
    /// </summary>
    public void LoadListDirectory(string contentType, string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(directory);

        if (!Directory.Exists(directory))
        {
            _diagnostics.Error("Directory not found.", new SourceLocation(directory, 0, 0));
            return;
        }

        EnsureType(contentType);
        var files = Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetRelativePath(directory, f).Replace('\\', '/'), StringComparer.Ordinal);

        foreach (var file in files)
            LoadList(contentType, file);
    }

    /// <summary>
    /// Loads a file whose root is a map. The list of definitions sits under <paramref name="listKey"/>;
    /// every other top-level key is stored as metadata for the type (see <see cref="GetMeta"/>).
    /// </summary>
    public void LoadWrapped(string contentType, string path, string listKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(listKey);
        var yaml = YamlLoader.LoadFile(path, _diagnostics);
        if (yaml is null)
            return;

        EnsureType(contentType);
        if (yaml.Root is not Dictionary<string, object?> root)
        {
            _diagnostics.Error(
                $"Expected a map containing a '{listKey}' list at the top level.",
                (yaml.Root is null ? null : yaml.LocationOf(yaml.Root)) ?? new SourceLocation(path, 0, 0));
            return;
        }

        var meta = _meta[contentType];
        foreach (var (key, value) in root)
        {
            if (key == listKey)
                continue;

            if (!meta.TryAdd(key, value))
                _diagnostics.Error($"Metadata key '{key}' for {contentType} is already defined in another file.",
                    yaml.LocationOf(root, key));
        }

        switch (root.GetValueOrDefault(listKey))
        {
            case List<object?> entries:
                AddEntries(contentType, entries, yaml);
                break;
            case null when !root.ContainsKey(listKey):
                _diagnostics.Error($"Missing '{listKey}' list.", yaml.LocationOf(root));
                break;
            case null:
                break; // `listKey:` with no entries.
            default:
                _diagnostics.Error($"'{listKey}' must be a list.", yaml.LocationOf(root, listKey));
                break;
        }
    }

    /// <summary>Returns a definition. Throws <see cref="KeyNotFoundException"/> if there is none.</summary>
    public Definition Get(string contentType, string id) =>
        TryGet(contentType, id) ?? throw new KeyNotFoundException($"No {contentType} definition with id '{id}'.");

    /// <summary>Returns a definition, or null if there is none.</summary>
    public Definition? TryGet(string contentType, string id)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        ArgumentNullException.ThrowIfNull(id);
        return _byId.TryGetValue(contentType, out var byId) ? byId.GetValueOrDefault(id) : null;
    }

    public bool Has(string contentType, string id) => TryGet(contentType, id) is not null;

    /// <summary>All definitions of a type in load order. Empty if the type has none.</summary>
    public IReadOnlyList<Definition> GetAll(string contentType) =>
        _ordered.TryGetValue(contentType, out var list) ? list : [];

    /// <summary>Metadata loaded by <see cref="LoadWrapped"/> for a type. Empty if there is none.</summary>
    public IReadOnlyDictionary<string, object?> GetMeta(string contentType) =>
        _meta.TryGetValue(contentType, out var meta) ? meta : new Dictionary<string, object?>();

    private void EnsureType(string contentType)
    {
        if (_byId.ContainsKey(contentType))
            return;

        _byId[contentType] = new Dictionary<string, Definition>(StringComparer.Ordinal);
        _ordered[contentType] = [];
        _meta[contentType] = new Dictionary<string, object?>(StringComparer.Ordinal);
        _types.Add(contentType);
    }

    private void AddEntries(string contentType, List<object?> entries, YamlLoadResult yaml)
    {
        var listLocation = yaml.LocationOf(entries);
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i] is not Dictionary<string, object?> entry)
            {
                _diagnostics.Error(
                    $"Entry {i} of {contentType} must be a map, but is {ValueConverter.Describe(entries[i])}.",
                    listLocation);
                continue;
            }

            var location = yaml.LocationOf(entry);
            var id = ReadId(contentType, entry, yaml, location);

            // Validate even without an id, so every missing field is reported in one run.
            if (!_validator.Validate(contentType, entry, _diagnostics, location) || id is null)
                continue;

            if (_byId[contentType].TryGetValue(id, out var existing))
            {
                var firstAt = existing.Source is null ? "" : $" (first defined at {existing.Source})";
                _diagnostics.Error($"Duplicate {contentType} id '{id}'{firstAt}.", yaml.LocationOf(entry, "id") ?? location);
                continue;
            }

            var definition = new Definition(contentType, id, entry, location);
            _byId[contentType][id] = definition;
            _ordered[contentType].Add(definition);
        }
    }

    private string? ReadId(
        string contentType, Dictionary<string, object?> entry, YamlLoadResult yaml, SourceLocation? location)
    {
        switch (entry.GetValueOrDefault("id"))
        {
            case string id when !string.IsNullOrWhiteSpace(id):
                return id;
            case null:
                // Reported by the validator if 'id' is required; otherwise report it here.
                if (!_validator.RequiredFields(contentType).Contains("id"))
                    _diagnostics.Error($"A {contentType} entry is missing required field 'id'.", location);
                return null;
            case var other:
                _diagnostics.Error(
                    $"The 'id' of a {contentType} entry must be a non-empty string, but is {ValueConverter.Describe(other)}.",
                    yaml.LocationOf(entry, "id") ?? location);
                return null;
        }
    }
}
