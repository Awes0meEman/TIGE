namespace Engine.Core;

/// <summary>A position in a source file. Line and column are 1-based; 0 means unknown.</summary>
public sealed record SourceLocation(string File, int Line, int Column)
{
    public override string ToString() => Line > 0 ? $"{File}:{Line}:{Column}" : File;
}
