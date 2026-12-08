namespace Engine.Tests;

/// <summary>Locates test fixtures, which are copied next to the test assembly on build.</summary>
internal static class Fixture
{
    public static string Path(params string[] parts) =>
        System.IO.Path.Combine([AppContext.BaseDirectory, "Fixtures", .. parts]);
}
