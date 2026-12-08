# TIGE Roadmap

This document defines what a feature-complete TIGE engine looks like and the order in which to build it. `ARCHITECTURE.md` describes the engine's design. Where the two disagree, the **decisions** below take precedence, and `ARCHITECTURE.md` is updated as each milestone lands.

---

## 1. Vision

TIGE is a deterministic, data-driven, tile-based engine. A game project supplies YAML (content, systems, maps) and registers a small set of C# rules, built-ins and generators. The engine:

- holds the whole world in one `GameState`, shared by many actors
- advances that world in fixed ticks
- runs behaviour expressed as effect lists and expressions in YAML
- produces per-viewer render snapshots that any client can draw

The engine knows nothing about networking, rendering technology, or any game concept.

### Feature-complete means

A game project could build each of the following **without changing the engine**:
- a multi-player shared world with maps linked by transitions
- per-party dungeon instances generated procedurally from a seed
- tick-based auto-battle between many entities
- timed actions (crafting, passive generation) and cooldowns
- saving, loading and migrating world state
- several different clients (text, sprite, web), all rendering the same snapshots

---

## 2. Decisions

| # | Decision | Consequence |
|---|---|---|
| D1 | **Multi-actor, no networking.** The engine supports many actors in one world and builds a snapshot per viewer. Transport, sessions and auth belong to the game's server project. | Events carry an `actor` id. There is no single "player" path. `SnapshotBuilder` works per viewer. |
| D2 | **Fixed tick loop.** The engine owns a deterministic fixed-rate tick, and the host calls `Tick()`. | Adds `Clock`, `Scheduler` and a built-in `tick` event. The engine never reads wall-clock time. |
| D3 | **Small expression language in YAML.** Effect values and guards may contain expressions (arithmetic, comparison, logic, `$$` variables, a few pure functions). | Still exactly four effect primitives. Expressions compute values; primitives apply them. Complex logic stays in C# rules and built-ins. |
| D4 | **Generic entities.** `world.entities.{id}` replaces `world.player_pos`, the NPC position maps and ground items. "Player", "npc" and "item" become game-defined kinds. | Snapshot layers are configured by the game, not hard-coded. Tile triggers and transitions work for any entity. |
| D5 | **Determinism.** Given the same content, seed and input events, a run produces identical state. | One seeded RNG lives in engine state. Dispatch order is stable. No wall clock and no unordered iteration where order is observable. |
| D6 | **Queued, ordered events.** `emit` appends to a FIFO queue that drains within the current tick. Handlers never re-enter each other. | Order is predictable. A per-tick event budget catches runaway emit loops. |

D5 and D6 follow from D1–D3. If you disagree with either, raise it before Milestone 1.

---

## 3. Component map

✅ = exists in the codebase (as a stub, or implemented if its milestone is done). Everything else is new.

### Core (`Engine.Core`)

| Component | Responsibility |
|---|---|
| ✅ `GameState` | Dot-path `Get`/`Set`/`Add`/`Remove` over nested dictionaries. Typed reads. Records changed paths for snapshots and persistence. |
| ✅ `Definition` | Read-only wrapper over a content dictionary, with typed and dot-path access. |
| ✅ `ContentRegistry` | Loads content types from files or whole directories. Lookups, metadata, cross-reference checks. |
| ✅ `SchemaValidator` | Required fields per content type. The engine registers `maps` and `tilesets` (and `entity_kinds` once M3/M4 define them); games add their own with `Require(...)`. |
| `YamlLoader` | The only place YamlDotNet is used. Converts parsed YAML into `Dictionary<string, object>`, `List<object>`, `long`, `double`, `bool`, `string` and `null`, and keeps file and line for diagnostics. |
| `Diagnostics` | Collects load-time errors with file and line, so you see every problem in one run instead of one per run. Also provides runtime logging and event tracing. |
| ✅ `EventBus` | FIFO queue, stable subscriber order, per-tick event budget (D6). |
| `Expressions` | Parser and evaluator for D3. Resolves `$$` variables and is pure (no side effects). |
| ✅ `EffectExecutor` | The four primitives, each with an optional `when:` guard expression. `add` appends to lists and sums numbers. Also dispatches built-ins. |
| ✅ `RuleRegistry` / ✅ `RuleContext` | Named rules and ordered evaluation. The context exposes the event payload, rule params, state, content, actor and an expression evaluator. |
| `BuiltinRegistry` | Named built-ins for `call`. Split out of `EffectExecutor` so it can be validated at load. |
| ✅ `SystemLoader` | Loads system YAML and wires it to the bus. At load it rejects unknown rule names, unknown built-ins and expressions that fail to parse. |
| `Clock` / `Scheduler` | Fixed tick counter. Delayed and recurring events, keyed timers that can be cancelled, all stored in `GameState` so they are saved too. |
| `Random` | Seeded, serialisable RNG. Available to rules, built-ins, generators and expressions (`rand()`, `roll()`). |
| `EngineHost` / `EngineBuilder` | The public entry point. Register rules, built-ins, generators and schemas; load content, systems and maps; `Start(seed)`, `Tick()`, `Enqueue(event)`, `Save()`, `Load()`. Replaces the old `GameBootstrap` and `EngineContext`. |

### World (`Engine.Map`, `Engine.World`)

| Component | Responsibility |
|---|---|
| `EntityStore` | A typed facade over `world.entities.{id}` holding `kind`, `map`, `x`, `y`, `art` and any game fields. Spawn, despawn, move, and query by position, map or kind. |
| ✅ `TileGrid` / ✅ `TileInstance` | Parsed grid with tile data merged from tileset and legend. Bounds and walkability checks. |
| ✅ `MapLoader` | Builds grids from map YAML **or** from generator output. Manages map **instances**: several live copies of one map, such as separate dungeon runs. Handles `map.transition` for any entity. |
| `Spatial` | Neighbours, range and area queries, line of sight, and A* pathfinding over a `TileGrid`, with a walkability predicate the caller can supply. |
| ✅ `MapRules` | Generic rules the engine ships, such as `tile_in_bounds`, `tile_walkable` and `tile_free`. They describe tiles and positions, never game concepts. |
| `GeneratorRegistry` | Named C# map generators, `(params, Random) → grid + legend + placements`, registered by the game and invoked from YAML or built-ins. |

### Presentation (`Engine.Render`)

| Component | Responsibility |
|---|---|
| `LayerData` / `CellSnapshot` / `FullSnapshot` / `DeltaSnapshot` | Raw IDs only. Layer order comes from game-defined `entity_kinds` (D4). |
| `Viewer` | A camera bound to an entity or a fixed point, with a viewport size and an optional visibility predicate for fog of war. |
| `SnapshotBuilder` | Builds full and delta snapshots **per viewer**. Delta tracking is keyed by viewer and map instance. `BuildDelta()` returns null when nothing changed. |
| `PresentationEvents` | Events marked for clients (damage numbers, sounds, animations), delivered alongside snapshots and filtered per viewer. |
| `IRenderer` | Interface only. Implementations live in client projects. |

### Persistence (`Engine.Persistence`)

| Component | Responsibility |
|---|---|
| `StateSerializer` | Saves and loads `GameState`, including RNG, clock, scheduler and entities, to a stable format with a version number. |
| `Migrations` | Upgrades saves from older versions, either through game-registered functions or YAML effect lists. |

---

## 4. Milestones

Each milestone ends with working, tested code. Test fixtures stay minimal and neutral (see CLAUDE.md).

### M0: Foundations ✅ done
`YamlLoader`, `Diagnostics`, `GameState`, `Definition`, `SchemaValidator`, `ContentRegistry`.
**Done when** fixture YAML loads into typed dictionaries; missing required fields are reported with file and line; dot-path reads and writes work, including change tracking.

### M1: Behaviour
`EventBus`, `Expressions`, `EffectExecutor`, `RuleRegistry`/`RuleContext`, `BuiltinRegistry`, `SystemLoader`, and a first version of `EngineHost`.
**Done when** a fixture system can be triggered by an event, check rules, run guarded effects with expressions, emit follow-up events in a deterministic order, and report a misconfigured system at load time.

### M2: Time and determinism
`Clock`, `Scheduler`, `Random`, and `Tick()` on `EngineHost`.
**Done when** delayed and recurring events fire on the right tick, timers can be cancelled, and two runs with the same seed and inputs produce identical state.

### M3: World
`EntityStore`, `TileGrid`, `MapLoader` (authored maps and instances), tile `on_enter`/`on_interact` triggers for any entity, transitions, `MapRules`, `Spatial`.
**Done when** several entities move around two linked maps and two instances of the same map, triggers and transitions fire, and pathfinding avoids non-walkable tiles.

### M4: Presentation
Snapshot types, game-configured layers, `Viewer`, per-viewer `SnapshotBuilder`, `PresentationEvents`, `IRenderer`.
**Done when** two viewers on different maps each receive correct full and delta snapshots, an unchanged tick yields `null`, and presentation events reach only the viewers that should see them.

### M5: Persistence
`StateSerializer`, `Migrations`.
**Done when** a save made mid-run reloads and keeps running exactly like the original, timers and RNG included, and an older save version migrates.

### M6: Procedural maps
`GeneratorRegistry`, plus support in `MapLoader` for instantiating generated maps.
**Done when** a fixture generator produces the same map instance from the same seed, and entities can transition into it and back out.

### M7: Tooling and hardening
- cross-reference validation (for example, a map legend that names a tileset tile which doesn't exist)
- content templates (`extends:`)
- hot reload of content and systems
- event tracing for debugging
- a `validate` command for game authors
- performance budgets for ticks and snapshots
- packaging the engine for consuming projects (NuGet or project reference)

**Done when** a consuming game can reference the engine, validate its content, and run headless.

### Dependencies

```
M0 ─► M1 ─► M2 ─► M3 ─► M4
                  │     │
                  │     └─► M5   (needs every kind of state to exist)
                  └─► M6         (needs map instances and RNG)
M7 runs alongside the others once M1 lands.
```

---

## 5. Open questions

Settle each of these before the milestone it blocks.

| Blocks | Question |
|---|---|
| M1 | **Expression syntax.** How do expressions appear in YAML? A prefix (`"= $$xp * 1.5"`), a wrapper (`{ expr: ... }`), or `${...}` interpolation? Which functions are allowed (`min`, `max`, `floor`, `rand`, `has`, `len`)? |
| M1 | **Failure semantics.** What happens when an effect throws at runtime (bad path, type mismatch)? Options: log and skip, abort the remaining effects, or halt the tick. |
| M1 | **Event budget.** What is the per-tick event limit, and is hitting it an error or a warning? |
| M2 | **Tick rate.** Does the engine define ticks per second, or is a tick an abstract unit that the host paces? |
| M3 | **Entity identity.** Who assigns entity IDs (the game, or the engine with a generated prefix)? Can several entities occupy one tile? |
| M4 | **Visibility.** Is fog of war an engine feature (a visibility predicate on the viewer) or left entirely to the game? |
| M4 | **Non-map UI.** Do snapshots include selected state paths for HUDs (inventory, stats), or do clients read state through a separate query API? |
| M5 | **Save format.** YAML, JSON or binary? Do maps save as full grids, or as a seed plus changes? |
| M7 | **Mods and overrides.** Can a later content directory override definitions from an earlier one? |
