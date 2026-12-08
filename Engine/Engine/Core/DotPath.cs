namespace Engine.Core;

/// <summary>Splits and walks dot-paths such as <c>a.b.c</c> over nested string-keyed dictionaries.</summary>
internal static class DotPath
{
    /// <summary>Splits a path into segments. Throws if the path is empty or has an empty segment.</summary>
    public static string[] Split(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var segments = path.Split('.');
        if (segments.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException($"Invalid path '{path}': paths are dot-separated, non-empty segments.", nameof(path));
        return segments;
    }

    /// <summary>
    /// Walks <paramref name="segments"/> from <paramref name="root"/>. Returns false if any segment is
    /// missing or passes through a value that is not a dictionary. A key that exists with a null value
    /// counts as found.
    /// </summary>
    public static bool TryResolve(object? root, IReadOnlyList<string> segments, out object? value)
    {
        var current = root;
        foreach (var segment in segments)
        {
            if (current is not IReadOnlyDictionary<string, object?> map || !map.TryGetValue(segment, out current))
            {
                value = null;
                return false;
            }
        }

        value = current;
        return true;
    }
}
