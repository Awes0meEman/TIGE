namespace Engine.Core;

/// <summary>A single problem found while loading or validating engine input.</summary>
public sealed record Diagnostic(DiagnosticSeverity Severity, string Message, SourceLocation? Location)
{
    public override string ToString()
    {
        var severity = Severity == DiagnosticSeverity.Error ? "error" : "warning";
        return Location is null ? $"{severity}: {Message}" : $"{Location}: {severity}: {Message}";
    }
}
