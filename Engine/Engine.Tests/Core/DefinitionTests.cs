using Engine.Core;

namespace Engine.Tests.Core;

public class DefinitionTests
{
    private static Definition Widget()
    {
        var diagnostics = new Diagnostics();
        var yaml = YamlLoader.LoadString(
            """
            id: w1
            name: Widget
            size: 3
            ratio: 0.5
            whole: 4.0
            label: "42"
            empty: ~
            tags: [a, b]
            numbers: [1, 2, 3]
            parts:
              - kind: x
              - kind: y
            nested:
              deeper:
                value: 9
            """, "w.yaml", diagnostics)!;
        Assert.False(diagnostics.HasErrors);
        return new Definition("widgets", "w1", (Dictionary<string, object?>)yaml.Root!);
    }

    [Fact]
    public void Get_reads_and_converts_top_level_fields()
    {
        var w = Widget();
        Assert.Equal("Widget", w.Get<string>("name"));
        Assert.Equal(3, w.Get<int>("size"));
        Assert.Equal(3L, w.Get<long>("size"));
        Assert.Equal(3.0, w.Get<double>("size"));
        Assert.Equal(0.5, w.Get<double>("ratio"));
        Assert.Equal(4, w.Get<int>("whole"));
    }

    [Fact]
    public void Get_never_parses_strings()
    {
        var error = Assert.Throws<InvalidCastException>(() => Widget().Get<int>("label"));
        Assert.Contains("label", error.Message);
        Assert.Contains("widgets 'w1'", error.Message);
    }

    [Fact]
    public void Get_rejects_lossy_numeric_conversions()
    {
        Assert.Throws<InvalidCastException>(() => Widget().Get<int>("ratio"));
    }

    [Fact]
    public void Get_throws_for_missing_or_null_fields()
    {
        var w = Widget();
        Assert.Throws<KeyNotFoundException>(() => w.Get<string>("missing"));
        Assert.Throws<KeyNotFoundException>(() => w.Get<string>("empty"));
    }

    [Fact]
    public void GetPath_reads_nested_fields()
    {
        var w = Widget();
        Assert.Equal(9, w.GetPath<int>("nested.deeper.value"));
        Assert.Throws<KeyNotFoundException>(() => w.GetPath<int>("nested.missing.value"));
    }

    [Fact]
    public void TryGet_and_TryGetPath_return_false_when_missing_or_null()
    {
        var w = Widget();
        Assert.True(w.TryGet<string>("name", out var name));
        Assert.Equal("Widget", name);
        Assert.False(w.TryGet<string>("missing", out _));
        Assert.False(w.TryGet<string>("empty", out _));
        Assert.True(w.TryGetPath<long>("nested.deeper.value", out var value));
        Assert.Equal(9L, value);
        Assert.False(w.TryGetPath<long>("nested.nope", out _));
    }

    [Fact]
    public void Has_and_HasPath_count_null_values_as_present()
    {
        var w = Widget();
        Assert.True(w.Has("empty"));
        Assert.False(w.Has("missing"));
        Assert.True(w.HasPath("nested.deeper"));
        Assert.False(w.HasPath("nested.nope"));
    }

    [Fact]
    public void GetList_converts_elements()
    {
        var w = Widget();
        Assert.Equal(["a", "b"], w.GetList<string>("tags"));
        Assert.Equal([1, 2, 3], w.GetList<int>("numbers"));
        Assert.Empty(w.GetList<string>("missing"));

        var parts = w.GetList<Dictionary<string, object?>>("parts");
        Assert.Equal(["x", "y"], parts.Select(p => p["kind"]));
    }

    [Fact]
    public void GetList_throws_for_non_lists_and_bad_elements()
    {
        var w = Widget();
        Assert.Throws<InvalidCastException>(() => w.GetList<string>("name"));
        Assert.Throws<InvalidCastException>(() => w.GetList<int>("tags"));
    }
}
