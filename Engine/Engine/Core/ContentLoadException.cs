namespace Engine.Core;

/// <summary>Thrown when loading finished with one or more errors. Lists every error found.</summary>
public sealed class ContentLoadException(IReadOnlyList<Diagnostic> errors)
    : Exception(FormatMessage(errors))
{
    public IReadOnlyList<Diagnostic> Errors { get; } = errors;

    private static string FormatMessage(IReadOnlyList<Diagnostic> errors) =>
        $"Content failed to load with {errors.Count} error(s):{Environment.NewLine}"
        + string.Join(Environment.NewLine, errors.Select(e => "  " + e));
}
