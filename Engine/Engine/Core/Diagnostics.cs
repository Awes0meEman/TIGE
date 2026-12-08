namespace Engine.Core;

/// <summary>
/// Collects problems found while loading content, so that every problem in a run is
/// reported together instead of stopping at the first one.
/// </summary>
public sealed class Diagnostics
{
    private readonly List<Diagnostic> _items = [];
    private int _errorCount;

    public IReadOnlyList<Diagnostic> All => _items;

    public IEnumerable<Diagnostic> Errors => _items.Where(d => d.Severity == DiagnosticSeverity.Error);

    public bool HasErrors => _errorCount > 0;

    public void Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        _items.Add(diagnostic);
        if (diagnostic.Severity == DiagnosticSeverity.Error)
            _errorCount++;
    }

    public void Error(string message, SourceLocation? location = null) =>
        Report(new Diagnostic(DiagnosticSeverity.Error, message, location));

    public void Warning(string message, SourceLocation? location = null) =>
        Report(new Diagnostic(DiagnosticSeverity.Warning, message, location));

    /// <summary>Throws a <see cref="ContentLoadException"/> listing every error, if there are any.</summary>
    public void ThrowIfErrors()
    {
        if (HasErrors)
            throw new ContentLoadException(Errors.ToList());
    }
}
