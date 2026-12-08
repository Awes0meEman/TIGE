using Engine.Core;

namespace Engine.Tests.Core;

public class GameStateTests
{
    [Fact]
    public void Set_creates_intermediate_maps_and_Get_reads_back()
    {
        var state = new GameState();
        state.Set("a.b.c", "value");

        Assert.Equal("value", state.Get("a.b.c"));
        Assert.IsType<Dictionary<string, object?>>(state.Get("a.b"));
    }

    [Fact]
    public void Get_returns_null_for_missing_segments_and_through_non_maps()
    {
        var state = new GameState();
        state.Set("a.b", 1);

        Assert.Null(state.Get("missing"));
        Assert.Null(state.Get("a.missing.deeper"));
        Assert.Null(state.Get("a.b.c"));
    }

    [Fact]
    public void Has_distinguishes_null_values_from_missing_paths()
    {
        var state = new GameState();
        state.Set("a.b", null);

        Assert.True(state.Has("a.b"));
        Assert.False(state.Has("a.c"));
    }

    [Fact]
    public void Set_through_a_non_map_throws_and_changes_nothing()
    {
        var state = new GameState();
        state.Set("a", 5);
        state.TakeChanges();

        var error = Assert.Throws<InvalidOperationException>(() => state.Set("a.b", 1));
        Assert.Contains("'a'", error.Message);
        Assert.Equal(5L, state.Get("a"));
        Assert.Empty(state.ChangedPaths);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a..b")]
    [InlineData(".a")]
    [InlineData("a.")]
    public void Invalid_paths_throw(string path)
    {
        Assert.Throws<ArgumentException>(() => new GameState().Get(path));
    }

    [Fact]
    public void Values_are_normalised_to_plain_types()
    {
        var state = new GameState();
        state.Set("i", 5);
        state.Set("f", 1.5f);
        state.Set("m", decimal.One);
        state.Set("list", new[] { 1, 2 });
        state.Set("map", new Dictionary<string, object?> { ["n"] = (short)3 });

        Assert.IsType<long>(state.Get("i"));
        Assert.IsType<double>(state.Get("f"));
        Assert.IsType<double>(state.Get("m"));
        Assert.Equal([1L, 2L], Assert.IsType<List<object?>>(state.Get("list")));
        Assert.Equal(3L, state.Get("map.n"));
    }

    [Fact]
    public void Set_copies_containers_so_later_caller_changes_do_not_leak_in()
    {
        var state = new GameState();
        var source = new Dictionary<string, object?> { ["x"] = 1L };
        state.Set("map", source);
        source["x"] = 99L;

        Assert.Equal(1L, state.Get("map.x"));
    }

    [Fact]
    public void Unsupported_value_types_throw_and_change_nothing()
    {
        var state = new GameState();
        Assert.Throws<ArgumentException>(() => state.Set("a.b", new object()));
        Assert.False(state.Has("a"));
    }

    [Fact]
    public void Add_appends_to_lists_creating_them_when_missing()
    {
        var state = new GameState();
        state.Add("items", "first");
        state.Add("items", "second");

        Assert.Equal(["first", "second"], state.GetList<string>("items"));
    }

    [Fact]
    public void Add_sums_numbers_starting_from_missing()
    {
        var state = new GameState();
        state.Add("n", 5);
        state.Add("n", 3);
        Assert.Equal(8L, state.Get("n"));

        state.Add("n", 0.5);
        Assert.Equal(8.5, state.Get("n"));
    }

    [Fact]
    public void Add_with_incompatible_types_throws()
    {
        var state = new GameState();
        state.Set("s", "text");
        state.Set("n", 1);

        Assert.Throws<InvalidOperationException>(() => state.Add("s", 1));
        Assert.Throws<InvalidOperationException>(() => state.Add("n", "text"));
    }

    [Fact]
    public void Add_overflowing_a_long_throws()
    {
        var state = new GameState();
        state.Set("n", long.MaxValue);
        Assert.Throws<OverflowException>(() => state.Add("n", 1));
    }

    [Fact]
    public void Remove_deletes_keys_and_reports_whether_anything_was_removed()
    {
        var state = new GameState();
        state.Set("a.b", 1);

        Assert.True(state.Remove("a.b"));
        Assert.False(state.Has("a.b"));
        Assert.True(state.Has("a"));
        Assert.False(state.Remove("a.b"));
        Assert.False(state.Remove("x.y.z"));
    }

    [Fact]
    public void TryGet_converts_without_loss()
    {
        var state = new GameState();
        state.Set("n", 7);
        state.Set("whole", 4.0);

        Assert.True(state.TryGet<int>("n", out var n));
        Assert.Equal(7, n);
        Assert.True(state.TryGet<int>("whole", out var whole));
        Assert.Equal(4, whole);
        Assert.True(state.TryGet<double>("n", out var d));
        Assert.Equal(7.0, d);
    }

    [Fact]
    public void TryGet_returns_false_for_missing_or_null()
    {
        var state = new GameState();
        state.Set("nothing", null);

        Assert.False(state.TryGet<int>("missing", out _));
        Assert.False(state.TryGet<string>("nothing", out _));
        Assert.Equal(-1, state.GetOrDefault("missing", -1));
    }

    [Fact]
    public void TryGet_with_wrong_or_lossy_type_throws()
    {
        var state = new GameState();
        state.Set("s", "5");
        state.Set("frac", 1.5);
        state.Set("big", long.MaxValue);

        Assert.Throws<InvalidCastException>(() => state.TryGet<int>("s", out _));
        Assert.Throws<InvalidCastException>(() => state.TryGet<int>("frac", out _));
        Assert.Throws<InvalidCastException>(() => state.TryGet<int>("big", out _));
    }

    [Fact]
    public void Changes_are_recorded_once_each_in_first_write_order()
    {
        var state = new GameState();
        state.Set("b", 1);
        state.Add("a", 1);
        state.Set("b", 2);
        state.Remove("a");

        Assert.Equal(["b", "a"], state.ChangedPaths);
        Assert.Equal(["b", "a"], state.TakeChanges());
        Assert.Empty(state.ChangedPaths);

        state.Set("c", 1);
        Assert.Equal(["c"], state.ChangedPaths);
    }

    [Fact]
    public void Failed_remove_records_no_change()
    {
        var state = new GameState();
        state.Remove("missing");
        Assert.Empty(state.ChangedPaths);
    }
}
