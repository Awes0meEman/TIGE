# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project status

TIGE ("TIGE Isn't a Game Engine") is a data-driven, tile-based game engine. Milestone **M0 (foundations) is implemented**: YAML loading, diagnostics, `GameState`, `Definition`, `SchemaValidator` and `ContentRegistry`. Every other class under `Engine/Engine/` is still an empty stub. `Docs/ARCHITECTURE.md` is the design spec to implement against, so read the relevant section before building any component. `Docs/ROADMAP.md` defines the feature-complete scope, the build order (milestones M0–M7) and the decisions that **override** ARCHITECTURE.md where they conflict (multiple actors, fixed ticks, the expression language, generic entities, determinism, queued events). Check its open questions before starting a milestone.

## Scope: engine only

This repository contains **only the engine**. Do not add any of these here:
- game logic, game content, or game systems
- clients, renderers, input handling, or assets
- a `Game` project, a `/content/` or `/systems/` directory, or a game bootstrap

Those belong in separate projects that reference the engine. The only game-like code allowed here is **test fixtures** (minimal YAML, rule functions and built-ins under the test project) that exercise engine behaviour. Prefer neutral fixture names (`widgets`, `test.event`) over game-flavoured ones. Game concepts in ARCHITECTURE.md (items, skills, doors, and so on) are illustrative examples, not features to implement.

## Build

```bash
dotnet build Engine/Engine.sln
dotnet test Engine/Engine.sln                                   # all tests
dotnet test Engine/Engine.sln --filter "FullyQualifiedName~GameState"   # subset
```

- Targets `net10.0` with nullable and implicit usings enabled. You need the .NET 10 SDK; the .NET 9 SDK cannot build it.
- Tests use xUnit in `Engine/Engine.Tests/`, which references the engine project. Mirror the engine's folders (`Core/`, `Map/`) and namespaces (`Engine.Tests.Core`, and so on).
- Test-only YAML goes under `Engine/Engine.Tests/Fixtures/`. It is copied to the output directory on build, so load it with `Path.Combine(AppContext.BaseDirectory, "Fixtures", ...)`.
- YAML parsing uses **YamlDotNet**, referenced by the engine project only. Only `Core/YamlLoader.cs` may use it. Everything else loads YAML through `YamlLoader`, which returns plain `Dictionary<string, object?>`, `List<object?>`, `long`, `double`, `bool`, `string` and `null` (ARCHITECTURE.md §8), plus source locations for diagnostics.
- The engine exposes `internal` members to `Engine.Tests` through `InternalsVisibleTo`.

## Layout

The code uses **one class per file** (ARCHITECTURE.md §3):
- `Engine/Engine/Core/` (namespace `Engine.Core`): GameState, EventBus, EffectExecutor, RuleRegistry, RuleContext, SystemLoader, ContentRegistry, SchemaValidator, Definition
  - Loading and diagnostics: YamlLoader, YamlLoadResult, Diagnostics, Diagnostic, DiagnosticSeverity, SourceLocation, ContentLoadException
  - Internal helpers: DotPath (path split and walk), ValueConverter (strict typed reads), StateValue (normalises values written to state)
- `Engine/Engine/Map/` (namespace `Engine.Map`): TileInstance, TileGrid, MapLoader, MapRules
- Planned: `Engine/Engine/Render/` (namespace `Engine.Render`): LayerData, CellSnapshot, FullSnapshot, DeltaSnapshot, IRenderer, SnapshotBuilder

## Core architecture principles

**"The engine executes primitives. It never knows what they mean."** Engine code must never reference game concepts ("recipe", "skill", "door", "quest") or depend on any game project. Game meaning lives in the consuming project's YAML and in the rule functions it registers.

- **Four effect primitives only:** `set {path, value}`, `add {path, value}`, `emit {event, payload}`, `call {fn, args}`. All behavior is expressed as YAML lists of these. `call` invokes registered built-ins and is a sparingly used escape hatch.
- **`$$` variable resolution** in effect values: `$$key` → `payload["key"]`. `$$item_id:dot.path` → look up the content definition, inferring the type by stripping `_id` and pluralising (`item_id` → `items`), then read `dot.path`. System `config` values are merged into the payload as `$$key`.
- **Load errors never throw mid-load.** Report them to the shared `Diagnostics` with a `SourceLocation`, skip the bad entry and keep going. The host calls `ThrowIfErrors()` once at the end. Follow this pattern for every new loader (systems, maps).
- **Dynamic definitions:** content definitions are `Dictionary<string, object>` wrapped by `Definition`, never typed model classes. A new YAML field must need zero C# changes. `SchemaValidator` enforces only required fields. The engine hard-codes requirements only for `maps` and `tilesets`; games register their own with `validator.Require(...)`.
- **GameState** is a nested dictionary accessed by dot-path. `Set` creates intermediate dicts, and reads return null on a missing segment. The engine owns only `world.*` (map and snapshot paths, ARCHITECTURE.md §9). Every other top-level bucket belongs to the game.
- **Systems are YAML** (`on`, `failure_event`, `rules`, `config`, `success_effects`), auto-loaded by `SystemLoader.LoadAll(dir)` from a directory the game supplies, and subscribed to the `EventBus`. Systems never call each other; they communicate only through events.
- **Rules** are `Func<RuleContext, bool>` registered by name. The engine provides the registry and evaluation loop, and the game supplies the rule functions. Rules are evaluated in order, and the first failure runs its `on_fail` effects, then emits `failure_event`. Rule params (every key except `check`/`on_fail`) reach the rule via `ctx.RuleParam()`.
- **Maps:** ASCII grids plus a tileset (what a char means) plus a per-map legend (instance data such as `target_map`). Legend lookup tries 2-char keys first, then 1-char. Space means void. The map system handles `map.transition` and emits `map.loaded`.
- **Rendering:** the engine only produces RenderSnapshots containing raw IDs (`ArtId`, `EntityId`) in layer stacks (Tile → Item → Npc → Player), and defines `IRenderer`. Implementations live in client projects. `BuildDelta()` returns null when nothing changed.

See ARCHITECTURE.md §13 for engine-side patterns (components, test fixtures) and consumer-side patterns, and §14 for what lives where. Update ARCHITECTURE.md when you change an engine contract: a primitive, a parsed YAML key, an engine-owned state path, or a public API.
