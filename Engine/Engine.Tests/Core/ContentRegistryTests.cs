using Engine.Core;

namespace Engine.Tests.Core;

public class ContentRegistryTests
{
    private readonly SchemaValidator _validator = new();
    private readonly Diagnostics _diagnostics = new();
    private readonly ContentRegistry _content;

    public ContentRegistryTests()
    {
        _validator.Require("widgets", "id", "name");
        _validator.Require("gadgets", "id", "name");
        _validator.Require("parts", "id", "name");
        _content = new ContentRegistry(_validator, _diagnostics);
    }

    private string Errors => string.Join("\n", _diagnostics.All);

    [Fact]
    public void LoadList_loads_definitions_with_typed_fields_and_source_locations()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "widgets.yaml"));

        Assert.False(_diagnostics.HasErrors, Errors);
        var small = _content.Get("widgets", "small_widget");
        Assert.Equal("widgets", small.Type);
        Assert.Equal("Small widget", small.Get<string>("name"));
        Assert.Equal(3, small.Get<int>("size"));
        Assert.Equal(1.5, small.Get<double>("weight"));
        Assert.True(small.Get<bool>("enabled"));
        Assert.Equal("42", small.Get<string>("label"));
        Assert.Equal(["red", "round"], small.GetList<string>("tags"));
        Assert.Equal("deep", small.GetPath<string>("nested.caption"));

        Assert.Equal(1, small.Source!.Line);
        Assert.EndsWith("widgets.yaml", small.Source.File);
        Assert.Equal(12, _content.Get("widgets", "large_widget").Source!.Line);
    }

    [Fact]
    public void Lookups_cover_present_and_missing_definitions()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "widgets.yaml"));

        Assert.True(_content.Has("widgets", "large_widget"));
        Assert.False(_content.Has("widgets", "nope"));
        Assert.Null(_content.TryGet("widgets", "nope"));
        Assert.Null(_content.TryGet("unknown_type", "small_widget"));
        var error = Assert.Throws<KeyNotFoundException>(() => _content.Get("widgets", "nope"));
        Assert.Contains("widgets", error.Message);
        Assert.Contains("nope", error.Message);
    }

    [Fact]
    public void GetAll_returns_definitions_in_load_order()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "widgets.yaml"));

        Assert.Equal(["small_widget", "large_widget"], _content.GetAll("widgets").Select(d => d.Id));
        Assert.Empty(_content.GetAll("unknown_type"));
        Assert.Equal(["widgets"], _content.ContentTypes);
    }

    [Fact]
    public void LoadWrapped_splits_definitions_from_metadata()
    {
        _content.LoadWrapped("gadgets", Fixture.Path("Content", "gadgets_wrapped.yaml"), "gadgets");

        Assert.False(_diagnostics.HasErrors, Errors);
        Assert.Equal(["gear", "spring"], _content.GetAll("gadgets").Select(d => d.Id));
        var meta = _content.GetMeta("gadgets");
        Assert.Equal(2L, meta["version"]);
        Assert.Equal(100L, ((Dictionary<string, object?>)meta["scale"]!)["base"]);
        Assert.False(meta.ContainsKey("gadgets"));
        Assert.Empty(_content.GetMeta("unknown_type"));
    }

    [Fact]
    public void LoadWrapped_reports_a_missing_list_key()
    {
        _content.LoadWrapped("gadgets", Fixture.Path("Content", "gadgets_wrapped.yaml"), "wrong_key");
        Assert.Contains(_diagnostics.Errors, e => e.Message.Contains("'wrong_key'"));
    }

    [Fact]
    public void LoadWrapped_twice_reports_conflicting_metadata()
    {
        var path = Fixture.Path("Content", "gadgets_wrapped.yaml");
        _content.LoadWrapped("gadgets", path, "gadgets");
        _content.LoadWrapped("gadgets", path, "gadgets");

        Assert.Contains(_diagnostics.Errors, e => e.Message.Contains("Metadata key 'version'"));
        Assert.Contains(_diagnostics.Errors, e => e.Message.Contains("Duplicate gadgets id 'gear'"));
    }

    [Fact]
    public void LoadListDirectory_loads_yaml_files_recursively_in_path_order()
    {
        _content.LoadListDirectory("parts", Fixture.Path("Content", "parts"));

        Assert.False(_diagnostics.HasErrors, Errors);
        Assert.Equal(["part_a", "part_b", "part_c"], _content.GetAll("parts").Select(d => d.Id));
    }

    [Fact]
    public void LoadListDirectory_reports_a_missing_directory()
    {
        _content.LoadListDirectory("parts", Fixture.Path("Content", "no_such_dir"));
        Assert.Contains("not found", Assert.Single(_diagnostics.Errors).Message);
    }

    [Fact]
    public void Invalid_entries_are_all_reported_in_one_run_and_skipped()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "invalid_widgets.yaml"));

        var errors = _diagnostics.Errors.ToList();
        Assert.Contains(errors, e => e.Message == "widgets 'no_name' is missing required field 'name'." && e.Location!.Line == 1);
        Assert.Contains(errors, e => e.Message == "A widgets entry is missing required field 'id'." && e.Location!.Line == 4);
        Assert.Contains(errors, e => e.Message.Contains("must be a non-empty string") && e.Location!.Line == 6);
        Assert.Contains(errors, e => e.Message.StartsWith("Entry 3 of widgets must be a map"));
        Assert.Contains(errors, e => e.Message.StartsWith("Duplicate widgets id 'good'") && e.Location!.Line == 14);
        Assert.Equal(5, errors.Count);

        // Only the first valid 'good' survives.
        var good = Assert.Single(_content.GetAll("widgets"));
        Assert.Equal("Good", good.Get<string>("name"));
    }

    [Fact]
    public void A_type_without_a_registered_id_requirement_still_requires_an_id()
    {
        var content = new ContentRegistry(new SchemaValidator(), _diagnostics);
        content.LoadList("unregistered", Fixture.Path("Content", "invalid_widgets.yaml"));

        Assert.Contains(_diagnostics.Errors, e => e.Message == "A unregistered entry is missing required field 'id'.");
    }

    [Fact]
    public void A_non_list_root_is_reported()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "not_a_list.yaml"));
        Assert.Contains("Expected a list", Assert.Single(_diagnostics.Errors).Message);
    }

    [Fact]
    public void Missing_files_are_reported()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "missing.yaml"));
        Assert.Contains("not found", Assert.Single(_diagnostics.Errors).Message);
    }

    [Fact]
    public void ThrowIfErrors_lists_every_error_with_file_and_line()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "invalid_widgets.yaml"));

        var exception = Assert.Throws<ContentLoadException>(_diagnostics.ThrowIfErrors);
        Assert.Equal(5, exception.Errors.Count);
        Assert.Contains("5 error(s)", exception.Message);
        Assert.Contains("invalid_widgets.yaml:1:3: error: widgets 'no_name'", exception.Message);
    }

    [Fact]
    public void ThrowIfErrors_does_nothing_when_loading_succeeded()
    {
        _content.LoadList("widgets", Fixture.Path("Content", "widgets.yaml"));
        _diagnostics.ThrowIfErrors();
    }
}
