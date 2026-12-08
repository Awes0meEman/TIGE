using Engine.Core;

namespace Engine.Tests.Core;

public class SchemaValidatorTests
{
    [Fact]
    public void Engine_content_types_are_registered_by_default()
    {
        var validator = new SchemaValidator();
        Assert.Equal(["id", "name", "tileset", "grid"], validator.RequiredFields("maps"));
        Assert.Equal(["id", "tiles"], validator.RequiredFields("tilesets"));
        Assert.Empty(validator.RequiredFields("widgets"));
    }

    [Fact]
    public void Require_adds_to_existing_fields_without_duplicates()
    {
        var validator = new SchemaValidator();
        validator.Require("widgets", "id", "name");
        validator.Require("widgets", "name", "size");

        Assert.Equal(["id", "name", "size"], validator.RequiredFields("widgets"));
    }

    [Fact]
    public void Validate_reports_every_missing_or_null_field()
    {
        var validator = new SchemaValidator();
        validator.Require("widgets", "id", "name", "size");
        var diagnostics = new Diagnostics();
        var location = new SourceLocation("w.yaml", 3, 1);

        var valid = validator.Validate(
            "widgets",
            new Dictionary<string, object?> { ["id"] = "w1", ["name"] = null },
            diagnostics,
            location);

        Assert.False(valid);
        Assert.Equal(2, diagnostics.Errors.Count());
        Assert.All(diagnostics.Errors, e => Assert.Equal(location, e.Location));
        Assert.Contains(diagnostics.Errors, e => e.Message == "widgets 'w1' is missing required field 'name'.");
        Assert.Contains(diagnostics.Errors, e => e.Message == "widgets 'w1' is missing required field 'size'.");
    }

    [Fact]
    public void Validate_passes_with_extra_fields()
    {
        var validator = new SchemaValidator();
        validator.Require("widgets", "id");
        var diagnostics = new Diagnostics();

        Assert.True(validator.Validate(
            "widgets", new Dictionary<string, object?> { ["id"] = "w1", ["anything"] = 1L }, diagnostics));
        Assert.Empty(diagnostics.All);
    }
}
