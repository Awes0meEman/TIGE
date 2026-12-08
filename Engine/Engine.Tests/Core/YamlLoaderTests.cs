using Engine.Core;

namespace Engine.Tests.Core;

public class YamlLoaderTests
{
    private static (object? Root, Diagnostics Diagnostics, YamlLoadResult? Result) Load(string yaml)
    {
        var diagnostics = new Diagnostics();
        var result = YamlLoader.LoadString(yaml, "test.yaml", diagnostics);
        return (result?.Root, diagnostics, result);
    }

    private static Dictionary<string, object?> LoadMap(string yaml)
    {
        var (root, diagnostics, _) = Load(yaml);
        Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.All));
        return Assert.IsType<Dictionary<string, object?>>(root);
    }

    [Theory]
    [InlineData("v: 42", 42L)]
    [InlineData("v: -7", -7L)]
    [InlineData("v: +3", 3L)]
    [InlineData("v: 0x1F", 31L)]
    [InlineData("v: 0o17", 15L)]
    [InlineData("v: 1.5", 1.5)]
    [InlineData("v: -2.5e3", -2500.0)]
    [InlineData("v: .5", 0.5)]
    [InlineData("v: true", true)]
    [InlineData("v: False", false)]
    [InlineData("v: hello", "hello")]
    [InlineData("v: 12abc", "12abc")]
    [InlineData("v: yes", "yes")] // YAML 1.2: 'yes' is a string, not a bool.
    public void Plain_scalars_are_typed_by_the_core_schema(string yaml, object expected)
    {
        var value = LoadMap(yaml)["v"];
        Assert.Equal(expected, value);
        Assert.IsType(expected.GetType(), value);
    }

    [Theory]
    [InlineData("v:")]
    [InlineData("v: ~")]
    [InlineData("v: null")]
    [InlineData("v: NULL")]
    public void Null_forms_load_as_null(string yaml)
    {
        var map = LoadMap(yaml);
        Assert.True(map.ContainsKey("v"));
        Assert.Null(map["v"]);
    }

    [Fact]
    public void Special_floats_load_as_doubles()
    {
        var map = LoadMap("a: .inf\nb: -.inf\nc: .nan");
        Assert.Equal(double.PositiveInfinity, map["a"]);
        Assert.Equal(double.NegativeInfinity, map["b"]);
        Assert.True(double.IsNaN((double)map["c"]!));
    }

    [Fact]
    public void Integers_too_large_for_long_become_doubles()
    {
        Assert.IsType<double>(LoadMap("v: 99999999999999999999")["v"]);
    }

    [Theory]
    [InlineData("v: \"42\"")]
    [InlineData("v: '42'")]
    [InlineData("v: !!str 42")]
    public void Quoted_and_str_tagged_scalars_stay_strings(string yaml)
    {
        Assert.Equal("42", LoadMap(yaml)["v"]);
    }

    [Fact]
    public void Block_scalars_stay_strings_and_keep_line_breaks()
    {
        var map = LoadMap("grid: |\n  ##\n  #.\n");
        Assert.Equal("##\n#.\n", map["grid"]);
    }

    [Fact]
    public void Matching_core_tags_are_accepted()
    {
        var map = LoadMap("a: !!int 5\nb: !!float 5\nc: !!bool true\nd: !!null ~");
        Assert.Equal(5L, map["a"]);
        Assert.Equal(5.0, map["b"]);
        Assert.Equal(true, map["c"]);
        Assert.Null(map["d"]);
    }

    [Fact]
    public void Mismatched_core_tag_is_an_error()
    {
        var (_, diagnostics, _) = Load("a: !!int hello");
        Assert.Contains(diagnostics.Errors, d => d.Message.Contains("does not match tag"));
    }

    [Fact]
    public void Unknown_tag_is_a_warning_and_loads_as_string()
    {
        var (root, diagnostics, _) = Load("a: !custom 5");
        Assert.False(diagnostics.HasErrors);
        Assert.Single(diagnostics.All);
        Assert.Equal("5", ((Dictionary<string, object?>)root!)["a"]);
    }

    [Fact]
    public void Containers_load_as_string_dictionaries_and_object_lists_in_source_order()
    {
        var map = LoadMap("z: 1\na:\n  - x\n  - inner: 2\nm: [1, 2]");
        Assert.Equal(["z", "a", "m"], map.Keys);

        var list = Assert.IsType<List<object?>>(map["a"]);
        Assert.Equal("x", list[0]);
        var inner = Assert.IsType<Dictionary<string, object?>>(list[1]);
        Assert.Equal(2L, inner["inner"]);
        Assert.Equal([1L, 2L], Assert.IsType<List<object?>>(map["m"]));
    }

    [Fact]
    public void Records_one_based_locations_for_containers_and_keys()
    {
        var (root, _, result) = Load("first: 1\nsecond:\n  inner: 2\n");
        var map = (Dictionary<string, object?>)root!;

        Assert.Equal(new SourceLocation("test.yaml", 1, 1), result!.LocationOf(map));
        Assert.Equal(new SourceLocation("test.yaml", 2, 1), result.LocationOf(map, "second"));
        var inner = map["second"]!;
        Assert.Equal(new SourceLocation("test.yaml", 3, 3), result.LocationOf(inner));
        Assert.Equal(new SourceLocation("test.yaml", 3, 3), result.LocationOf(inner, "inner"));
        Assert.Null(result.LocationOf(new object()));
    }

    [Fact]
    public void Invalid_yaml_reports_an_error_with_location_and_returns_null()
    {
        var (_, diagnostics, result) = Load("a: b: c");
        Assert.Null(result);
        var error = Assert.Single(diagnostics.Errors);
        Assert.Equal("test.yaml", error.Location!.File);
        Assert.Equal(1, error.Location.Line);
    }

    [Fact]
    public void Invalid_yaml_that_the_parser_cannot_locate_is_still_reported()
    {
        // YamlDotNet throws InvalidOperationException, with no position, for this input.
        var (_, diagnostics, result) = Load("a: [1, 2\nb: 3");
        Assert.Null(result);
        var error = Assert.Single(diagnostics.Errors);
        Assert.Equal("test.yaml", error.Location!.File);
    }

    [Fact]
    public void Duplicate_keys_are_reported()
    {
        var (_, diagnostics, _) = Load("a: 1\na: 2");
        var error = Assert.Single(diagnostics.Errors);
        Assert.Contains("a", error.Message);
        Assert.Equal(2, error.Location!.Line);
    }

    [Fact]
    public void Non_scalar_keys_are_reported()
    {
        var (_, diagnostics, _) = Load("? [a, b]\n: 1");
        Assert.Contains(diagnostics.Errors, d => d.Message.Contains("keys"));
    }

    [Fact]
    public void Multiple_documents_are_an_error()
    {
        var (_, diagnostics, result) = Load("a: 1\n---\nb: 2");
        Assert.Null(result);
        Assert.Contains(diagnostics.Errors, d => d.Message.Contains("single YAML document"));
    }

    [Fact]
    public void Empty_text_loads_with_null_root()
    {
        var (root, diagnostics, result) = Load("");
        Assert.NotNull(result);
        Assert.Null(root);
        Assert.Empty(diagnostics.All);
    }

    [Fact]
    public void Missing_file_is_an_error()
    {
        var diagnostics = new Diagnostics();
        Assert.Null(YamlLoader.LoadFile(Fixture.Path("does_not_exist.yaml"), diagnostics));
        Assert.Contains("not found", Assert.Single(diagnostics.Errors).Message);
    }
}
