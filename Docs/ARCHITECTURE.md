# TIGE Engine Architecture Reference

A living reference document covering the architectural decisions behind TIGE, a data-driven game engine. It is a guide for contributors to the engine, and for authors of game projects that consume it.

> **Scope of this repository.** This repo contains the engine only. Games, game content, game rules, and clients (renderers, input layers) live in separate projects that reference the engine. Game-specific code or YAML in this repo exists **only as test fixtures**. Game concepts that appear in this document (items, skills, doors, recipes, and so on) are illustrative examples of what a consuming game might build. They are not engine features.

> **Pending revisions.** [`ROADMAP.md`](ROADMAP.md) §2 records decisions that change parts of this document: multiple actors, a fixed tick loop, a YAML expression language, generic entities, determinism, and queued events. Most affected are the single-player `world.player_pos` path, the hard-coded Tile → Item → Npc → Player layers, and the list-only `add`. Where the two documents conflict, the roadmap wins until this document is updated.

---

## Table of Contents

1. [Project Overview](#1-project-overview)
2. [Core Philosophy](#2-core-philosophy)
3. [File Structure](#3-file-structure)
4. [The Engine Layer](#4-the-engine-layer)
5. [The Effect System](#5-the-effect-system)
6. [The Rule System](#6-the-rule-system)
7. [The System Loader](#7-the-system-loader)
8. [Content Registry](#8-content-registry)
9. [Game State](#9-game-state)
10. [The Map System](#10-the-map-system)
11. [The Render Snapshot](#11-the-render-snapshot)
12. [YAML Schemas](#12-yaml-schemas)
13. [Contributor Patterns](#13-contributor-patterns)
14. [What Lives Where](#14-what-lives-where)

---

## 1. Project Overview

TIGE ("TIGE Isn't a Game Engine") is a data-driven, tile-based game engine. A game is defined almost entirely in YAML: content definitions, event-driven systems, and maps. A small set of C# rule functions and built-ins, registered by the game at startup, fills in the rest. The engine produces render snapshots of raw IDs, so any client can draw a game: text, sprite, browser, or headless.

### What the engine provides

- **Game state.** A nested dictionary with dot-path access.
- **Event bus.** Publish/subscribe routing between systems.
- **Effect execution.** Four primitives (`set`, `add`, `emit`, `call`) with `$$` variable resolution.
- **Rule registry.** Named boolean rule functions that games register.
- **System loader.** YAML systems wired to the event bus.
- **Content registry.** Dynamic, schema-light YAML definitions.
- **Map system.** ASCII-grid maps, tilesets, legends, and map transitions.
- **Render snapshots.** Full and delta snapshots of layered raw IDs for clients to resolve.

### What the engine does not provide

- Any game concept: skills, items, combat, quests, crafting, NPC behaviour, and so on.
- Any client: renderers, input handling, asset loading, UI.
- Any shipped content or systems, apart from test fixtures.

---

## 2. Core Philosophy

> The engine executes primitives. It never knows what they mean.

Every architectural decision flows from this principle. Game concepts such as skills, recipes, doors, quests and NPCs live entirely in a game project's YAML and in the rule functions that game registers. The engine core has no knowledge of any of them.

### The three layers

```
┌─────────────────────────────────────────────────────┐
│          GAME PROJECT  (separate repository)         │
│  YAML: content · systems · maps · tilesets           │
│  C#:   rule functions · built-ins · bootstrap        │
└────────────────────┬────────────────────────────────┘
                     │ loaded and registered into
┌────────────────────▼────────────────────────────────┐
│           TIGE ENGINE  (this repository)             │
│  GameState · EventBus · EffectExecutor               │
│  RuleRegistry · SystemLoader · ContentRegistry       │
│  MapLoader · TileGrid · SnapshotBuilder              │
│  Knows: set, add, emit, call, dot-paths, events     │
│  Does NOT know: skills, crafting, doors, quests     │
└────────────────────┬────────────────────────────────┘
                     │ exposes state via RenderSnapshot
┌────────────────────▼────────────────────────────────┐
│          CLIENTS  (separate repositories)            │
│  Text renderer · Sprite renderer · Web client        │
│  Implement IRenderer · Resolve own art references   │
└─────────────────────────────────────────────────────┘
```

Only the middle layer lives in this repository. Tests here may define small fixture games (YAML plus rule functions) to exercise the engine, but those fixtures are not shipped and must not be depended on.

### Key decisions

- **Data-driven by default.** If something can be expressed in YAML, it is.
- **Dynamic definitions.** Content definitions are `Dictionary<string, object>`, not typed C# classes. Adding a new field to any YAML file requires zero C# changes.
- **Hybrid rule system.** Game systems are defined in YAML (trigger, rules, effects). Rule *logic* lives in small registered C# functions. Adding a new game system = new YAML file. Adding a new rule type = one C# function + one `Register()` call.
- **Event-driven architecture.** Systems never call each other. Everything communicates through the event bus. A system emits an event; other systems subscribe to it.
- **Client-side rendering.** The engine produces a `RenderSnapshot` carrying raw IDs and positions. Clients resolve art references from their own asset cache. The engine never knows how it is displayed.

---

## 3. File Structure

### This repository (engine)

The code uses one class per file.

```
/Docs/
  ARCHITECTURE.md       This document

/Engine/
  Engine.sln
  Engine/               Engine class library
    Core/               (namespace Engine.Core)
      GameState, EventBus, EffectExecutor, RuleContext, RuleRegistry,
      SystemLoader, ContentRegistry, SchemaValidator, Definition
    Map/                (namespace Engine.Map)
      TileInstance, TileGrid, MapLoader, MapRules
    Render/             (planned, namespace Engine.Render)
      LayerData, CellSnapshot, FullSnapshot, DeltaSnapshot,
      IRenderer, SnapshotBuilder
  Engine.Tests/         xUnit engine tests (mirror Core/, Map/, ...)
    Fixtures/           Minimal test-only YAML, copied to the build output
```

Test fixtures exist only to exercise engine behaviour. Keep them minimal and generic where possible (for example `widgets`, `test_event`, `flag_is_set`). They are not a game and must not grow into one.

### A consuming game project (separate repository)

A game references the engine and supplies everything game-specific. The following layout is a suggestion, not a requirement:

```
/content/        Content definitions, one YAML file per content type
                 (for example items.yaml, tilesets.yaml, maps.yaml)
/systems/        System YAML files, auto-loaded by SystemLoader
/src/Game/       Rule functions, built-ins, and the game's bootstrap
                 (registers rules, built-ins and schema requirements,
                 then loads content, systems and maps)
/src/Client.*/   One or more clients that implement IRenderer
```

---

## 4. The Engine Layer

The engine is intentionally minimal. Its core contains five concepts:

| Component | Responsibility |
|---|---|
| `GameState` | Dot-path read/write over a structured dictionary |
| `EventBus` | Publish/subscribe event routing between systems |
| `EffectExecutor` | Executes the four primitives with `$$` variable resolution |
| `RuleRegistry` | Maps rule name strings to rule functions |
| `SystemLoader` | Reads system YAML files and wires them to the event bus |

Supporting these are `ContentRegistry`, `SchemaValidator` and `Definition` (§8), the map system (§10), and render snapshots (§11).

The engine has no dependency on any game project. It contains no strings like `"recipe"`, `"skill"`, `"door"`, or any other game concept. The only names it hard-codes are its own conventions: the YAML keys it parses (`on`, `rules`, `grid`, `legend`, and so on), the `world.*` paths the map system owns (§9), and the events it emits or handles itself (`map.transition`, `map.loaded`).

---

## 5. The Effect System

Every behavior in the game — milestone unlocks, crafting results, door interactions, tile entry — is expressed as a list of effect primitives. There are exactly four:

```
set  { path, value }         Write a value into game state at a dot-path
add  { path, value }         Append a value to a list in game state
emit { event, payload }      Fire an event onto the event bus
call { fn, args }            Invoke a named built-in function (escape hatch)
```

### How effects flow

```
YAML effect list
      │
      ▼
EffectExecutor.Execute(effects, context)
      │
      ├── Resolve $$ variables from context
      │     $$key          → payload["key"]
      │     $$key:dot.path → content.Get(inferredType, payload["key"])
      │                       .GetPath("dot.path")
      │
      ├── set  → GameState.Set(path, value)
      ├── add  → GameState.Add(path, value)
      ├── emit → EventBus.Emit(event, payload)
      └── call → _builtins[fn](args)
```

### `$$` variable resolution

Effect values starting with `$$` are resolved from the current event context before execution. The engine infers content type from the payload key name:

```
$$item_id              → payload["item_id"]
$$item_id:craft_requirement.skill
                       → content.Get("items", payload["item_id"])
                                .GetPath("craft_requirement.skill")
```

Key suffix `_id` is stripped and pluralised to infer content type: `item_id → items`, `door_id → doors`, `npc_id → npcs`.

### Example: skill milestone effects in a game's YAML

```yaml
effects:
  - add:  { path: player.known_recipes, value: iron_sword }
  - add:  { path: player.known_recipes, value: iron_helmet }
  - emit: { event: base.worker_unlocked, payload: { worker: apprentice_smith, building: smithy } }
  - emit: { event: player.title_earned,  payload: { title_id: master_smith } }
```

The engine executes this list. It does not know what a recipe, worker, or title is.

---

## 6. The Rule System

Rules are named boolean functions. The engine provides the registry and the evaluation loop. The consuming game writes and registers the rule functions during its bootstrap. YAML system files reference them by name. When an event fires, the system's rule list is evaluated top-to-bottom. The first failing rule stops execution and fires that rule's `on_fail` effects.

### Rule function contract

```csharp
// Input:  RuleContext  (event payload + rule params + state + content)
// Output: bool         (true = pass, false = fail)
Func<RuleContext, bool>
```

### RuleContext API

```csharp
ctx.EventValue("item_id")              // read from event payload
ctx.EventValue<int>("target_x")        // typed read from payload
ctx.RuleParam<string>("source")        // read from YAML rule block params
ctx.StateValue<int>("player.skills.melee.level")  // read from game state
ctx.StateListContains("player.known_recipes", id) // check list membership
ctx.GetDefinition("items", "iron_sword")          // look up content definition
```

### Rule evaluation flow

```
System YAML rule list
        │
        ▼
RuleRegistry.EvaluateAll(ruleDefs, payload, state, content)
        │
        ├── For each rule def:
        │     Extract "check" name
        │     Extract rule params (everything except "check" and "on_fail")
        │     Construct RuleContext
        │     Call registered function → bool
        │
        ├── PASS → continue to next rule
        │
        └── FAIL → return on_fail effects to SystemLoader
                   (SystemLoader executes them + emits failure_event)
```

### Example — rule definition in YAML

```yaml
rules:
  - check: player_meets_requirement
    source: door                    # rule param — passed to ctx.RuleParam()
    on_fail:
      - emit: { event: door.blocked, payload: { reason: requirement_not_met } }

  - check: player_has_permission
    source: door
    on_fail:
      - emit: { event: door.blocked, payload: { reason: no_permission } }
```

### Example: generic game rules

The engine ships no game rules. These are examples of rules a game might register. They are generic enough to be reused across any system through a `source:` param, and they show the preferred style:

| Rule name | What it checks |
|---|---|
| `entity_exists` | A definition with the event's `{source}_id` exists in the registry |
| `player_meets_requirement` | Player meets the `requirement` block on the source definition (skill/item/stat) |
| `player_has_permission` | Player holds any permission from the source definition's `permissions` list |
| `player_has_flag` | `player.flags.{flag}` is true in game state |
| `state_contains` | A list at `path` in game state contains `value` |

---

## 7. The System Loader

A game system is a YAML file with four fields:

```yaml
on: event.name              # which event triggers this system
failure_event: event.failed # emitted if any rule fails (optional)
rules: [ ... ]              # list of rule checks to run in order
success_effects: [ ... ]    # effects to run if all rules pass
config:                     # static values available as $$key in effects
  xp_amount: 25
```

`SystemLoader.LoadAll(directory)` reads every `.yaml` file in the directory the game passes in, and subscribes each one to the event bus. **Adding a new game system only requires dropping a new YAML file into the game's systems directory.**

### System execution flow

```
Event fires on bus  (e.g. crafting.attempt)
        │
        ▼
SystemLoader handler (subscribed at startup)
        │
        ├── Merge config values into payload as $$key
        │
        ├── RuleRegistry.EvaluateAll(rules, payload, state, content)
        │        │
        │        ├── All pass → null returned
        │        └── Any fail → on_fail effects returned
        │
        ├── FAIL path:
        │     Execute on_fail effects
        │     Emit failure_event
        │     Return
        │
        └── PASS path:
              EffectExecutor.Execute(success_effects, payload)
```

---

## 8. Content Registry

Definitions are stored as `Dictionary<string, object?>`, with no typed C# model classes. Every field is dynamic. Adding a new field to any YAML file requires zero C# changes.

### YAML value types

`YamlLoader` is the only code that touches YamlDotNet. It turns every file into plain .NET values, so the rest of the engine and every game see only these types:

| YAML | .NET |
|---|---|
| mapping | `Dictionary<string, object?>` (ordinal keys, source order) |
| sequence | `List<object?>` |
| plain `~`, `null`, empty | `null` |
| plain `true` / `false` | `bool` |
| plain integer (`42`, `0x1F`, `0o17`) | `long` (`double` if too large) |
| plain float (`1.5`, `2e3`, `.inf`, `.nan`) | `double` |
| any other plain scalar | `string` |
| quoted (`"42"`) or block (`|`, `>`) scalar | `string`, always |

This is the YAML 1.2 core schema, so `yes`, `no`, `on` and `off` are strings. Explicit core tags (`!!str`, `!!int`, `!!float`, `!!bool`, `!!null`) are honoured. A value that doesn't match its tag is an error, and an unknown tag is a warning (the value is kept as a string). Duplicate keys, non-scalar keys and multi-document files are errors.

`YamlLoadResult.LocationOf(node)` and `LocationOf(map, key)` give the file, line and column of any loaded map, list or key, for use in diagnostics.

### Diagnostics

Loading never throws for bad content. Every problem is reported to a shared `Diagnostics` collector with its file, line and column. The bad entry is skipped and loading carries on, so one run reports every problem. Once everything is loaded, the host calls `diagnostics.ThrowIfErrors()`, which throws a `ContentLoadException` listing every error in this form:

```
content/items.yaml:14:3: error: items 'iron_sword' is missing required field 'type'.
```

### Loading

```csharp
var diagnostics = new Diagnostics();
var content = new ContentRegistry(validator, diagnostics);

// List file: the root is a list of definitions
content.LoadList("items", "content/items.yaml");

// Every .yaml/.yml file under a directory, recursively, in ordinal path order
content.LoadListDirectory("items", "content/items/");

// Wrapped file: the list sits under a key, and the other top-level keys become metadata
content.LoadWrapped("skills", "content/skills.yaml", listKey: "skills");
content.GetMeta("skills")["level_cap"];   // xp_curve, level_cap, ...

diagnostics.ThrowIfErrors();
```

A content type may be loaded from any number of files. These rules apply across all of them:
- Every entry must be a map with a non-empty string `id`, whether or not `id` is registered as required.
- Ids are unique within a type. A later duplicate is an error and is skipped.
- Metadata keys must not be redefined by another wrapped file.
- Definitions keep load order (`content.GetAll(type)`), so iteration is deterministic.

### Reading definitions

```csharp
Definition item = content.Get("items", "iron_sword");    // throws KeyNotFoundException if missing
Definition? item = content.TryGet("items", "iron_sword"); // null if missing
content.Has("items", "iron_sword");
content.GetAll("items");                                 // load order

item.Id; item.Type; item.Source;                   // "iron_sword", "items", file:line:col
item.Get<string>("name")                           // top-level field; throws if missing or null
item.GetPath<int>("craft_requirement.level")       // nested dot-path
item.TryGet<double>("weight", out var weight)      // false if missing or null
item.TryGetPath<string>("craft_requirement.skill", out var skill)
item.GetList<Dictionary<string, object?>>("effects") // list field; empty if missing
item.Has("training_cost"); item.HasPath("stats.attack") // true even if the value is null
```

Typed reads are strict. Numbers convert between numeric types only without loss: `4.0` reads as `int`, but `4.5` and out-of-range values throw `InvalidCastException`. Strings are never parsed, so a quoted `"5"` cannot be read as `int`. Error messages name the field and definition, for example `Field 'size' of widgets 'w1'`.

### Schema validation

`SchemaValidator` enforces required fields at load time. Only required fields are listed. Optional fields can appear freely in YAML without registration.

The engine registers requirements only for the content types it reads itself:

```csharp
// Built into the engine (the map system depends on these):
["maps"]     = { "id", "name", "tileset", "grid" }
["tilesets"] = { "id", "tiles" }
```

Games register their own content types during bootstrap:

```csharp
// In the consuming game's bootstrap:
validator.Require("items",  "id", "name", "type");
validator.Require("skills", "id", "name", "category");
```

---

## 9. Game State

All runtime state lives in `GameState`. The engine reserves the `world.*` bucket for the map system and render snapshots. Every other top-level bucket, such as `player.*` or `base.*`, belongs to the game.

### Dot-path access

```csharp
state.Get("player.skills.blacksmithing.level")      // object?; null if any segment is missing
state.Has("player.flags.met_king")                  // true even if the value is null
state.TryGet<int>("player.skills.blacksmithing.level", out var level)
state.GetOrDefault("player.gold", 0)
state.GetList<string>("player.known_recipes")       // empty if missing

state.Set("player.skills.blacksmithing.xp", 150)    // creates intermediate maps
state.Add("player.known_recipes", "iron_sword")     // list: append (creates the list if missing)
state.Add("player.skills.blacksmithing.xp", 25)     // number: sum (starts from the value if missing)
state.Remove("player.flags.met_king")               // false if it did not exist
```

- **Writes.** `Set` and `Add` create intermediate maps as needed. Writing through a segment that holds a non-map value throws `InvalidOperationException`, and a failed write changes nothing.
- **Normalised values.** On write, values are converted to the same plain types the YAML loader produces (`long`, `double`, `bool`, `string`, `null`, `Dictionary<string, object?>`, `List<object?>`), and containers are deep-copied. Other types throw `ArgumentException`. This keeps state serialisable (M5) and keeps callers' objects from changing state behind its back.
- **Reads.** Containers returned by reads are the live state. Treat them as read-only and write through `Set`, `Add` and `Remove`. Typed reads follow the same strict rules as `Definition`.
- **`Add`.** A list gets the value appended. Two numbers are summed, and the result stays a `long` only if both are whole numbers; `long` overflow throws. Any other combination throws.

### Change tracking

Every `Set`, `Add` and successful `Remove` records its path. `state.ChangedPaths` lists the paths written since the last `state.TakeChanges()`, in first-write order and without duplicates. `TakeChanges()` returns them and starts a new record. Snapshots (M4) and persistence (M5) use this to find what changed.

### Engine-owned paths

The map system and `SnapshotBuilder` read and write these paths:

| Path pattern | What it stores |
|---|---|
| `world.current_map` | Active map ID |
| `world.player_pos.x` / `.y` | Player tile coordinates |
| `world.maps.{map_id}.npcs.{npc_id}.x` / `.y` | NPC tile coordinates |
| `world.maps.{map_id}.ground_items.{x}_{y}.item_id` | Item on the ground |

### Example: game-owned paths

These are illustrative conventions a game might adopt. The engine never reads them.

| Path pattern | What it stores |
|---|---|
| `player.skills.{skill_id}.xp` / `.level` | Skill progress |
| `player.inventory` | List of item IDs |
| `player.permissions` | List of permission flags |
| `player.flags.{flag}` | Boolean flag (quest progress, one-time events) |
| `base.buildings.{building}.available_upgrades` | Upgrades ready to purchase |

---

## 10. The Map System

Static world maps are defined entirely in YAML and loaded into queryable `TileGrid` objects at startup.

### Two-layer tileset design

| Layer | File | Purpose |
|---|---|---|
| Tileset | `tilesets.yaml` | Defines what characters *mean* — sprite, walkability, default effects |
| Map legend | `maps.yaml` | Defines what characters mean *in this specific map* — instance data like `door_id`, `target_map` |

This separation means tile behavior is never repeated. Only instance-specific data (which door, which transition target) appears in individual map legends.

### ASCII grid format

```yaml
grid: |
  ################
  #..............#
  #..T.?.T.......#
  ##.####.#######
  ,,>A,,,,>B,,,,,
```

- Each character is one tile
- Two-character keys (`>A`, `>B`) distinguish multiple instances of the same tile type
- The engine tries two-character keys first, falls back to one character
- Spaces are void (impassable, not rendered)

### Map loading flow

```
content.LoadList("maps", "content/maps.yaml")
content.LoadList("tilesets", "content/tilesets.yaml")
        │
        ▼
MapLoader.LoadAll()
        │
        ├── For each map definition:
        │     ResolveTileset(tileset_id) → char → tile data dict
        │     ResolveLegend(map def)     → key  → merged tile data dict
        │     Parse ASCII grid line by line
        │       For each position:
        │         Try 2-char legend key, then 1-char
        │         Merge: tileset defaults ← legend overrides
        │         Create TileInstance(x, y, char, mapId, mergedData)
        │     PlaceNpcs  → world.maps.{id}.npcs.{npc_id}.{x,y}
        │     PlaceItems → world.maps.{id}.ground_items.{x_y}.{item_id,qty}
        │
        └── Store TileGrid keyed by map ID
```

### Tile capabilities

Each tile can define any of:

```yaml
walkable: true/false          # movement rule uses this
on_enter:  [ effects ]        # fires when player steps onto tile
on_interact: [ effects ]      # fires when player interacts with tile
door_id: castle_gate          # instance data — referenced by $$tile.door_id in effects
target_map: blacksmith_district  # transition destination
target_x: 7
target_y: 1
```

### Map transitions

Transition tiles (`>`, `<`) carry `target_map`, `target_x`, `target_y` in their legend entry. Their `on_enter` effect emits `map.transition`. `MapLoader` subscribes to this event and calls `ActivateMap(targetMap, tx, ty)`, which updates `world.current_map` and `world.player_pos`.

```
Player steps on > tile
        │
        ▼
movement system fires resolve_tile_and_fire_entry built-in
        │
        ▼
tile.on_enter: emit map.transition { target_map, target_x, target_y }
        │
        ▼
MapLoader.OnMapTransition handler
        │
        ▼
MapLoader.ActivateMap(targetMap, tx, ty)
  state.Set("world.current_map", targetMap)
  state.Set("world.player_pos.x", tx)
  state.Set("world.player_pos.y", ty)
  bus.Emit("map.loaded", { map_id, spawn_x, spawn_y })
```

### Example: a game's movement system

The engine does not define movement. A game implements it as a system YAML, using rules it registers (which may wrap `TileGrid` queries such as `InBounds` and `IsWalkable`) and a built-in that fires the tile's `on_enter` effects:

```
Input layer emits: player.move { target_x, target_y }
        │
        ▼
systems/movement.yaml handler
        │
        ├── Rule: tile_in_bounds   → grid.InBounds(x, y)
        ├── Rule: tile_is_walkable → grid.IsWalkable(x, y)
        │
        ├── FAIL → emit movement.blocked { reason }
        │
        └── PASS:
              set world.player_pos.x = $$target_x
              set world.player_pos.y = $$target_y
              call resolve_tile_and_fire_entry { x, y }
              emit player.moved { x, y }
```

---

## 11. The Render Snapshot

The engine's only rendering responsibility is producing a `RenderSnapshot`. Clients consume it and render however they like. The engine never knows how it is displayed.

### Snapshot types

**`FullSnapshot`** — complete map state. Sent on initial load and map transitions. Clients discard their current frame and rebuild entirely.

**`DeltaSnapshot`** — only cells that changed since the last snapshot. Clients apply these on top of their current frame. `BuildDelta()` returns `null` if nothing changed — the game loop skips the render call.

### What a snapshot carries

```
Raw IDs only — no resolved art, no sprite paths, no ASCII arrays.
Clients resolve art references from their own asset cache.

CellSnapshot:
  x, y
  LayerStack: [ LayerData, ... ]   bottom → top

LayerData:
  Kind:     Tile | Item | Npc | Player
  ArtId:    string  (cache key clients use for art lookup)
  EntityId: string  (npc_id, item_id — null for tile/player layers)
```

### Layer resolution

```
For each tile position (x, y):

  Layer 0 — Tile (always present)
    ArtId = tile name from tileset definition

  Layer 1 — Item (if ground item present at x_y in world state)
    ArtId = "item_ground_{item_id}" if entity art exists,
            else "item_ground" (generic fallback)

  Layer 2 — NPC (if any NPC positioned at x, y in world state)
    ArtId = npc.entity_art if set,
            else "npc_default"

  Layer 3 — Player (if player_pos matches x, y)
    ArtId = "player"

Text client:   renders LayerStack.Top (highest priority layer present)
Sprite client: iterates full stack bottom → top, composites with alpha
```

### IRenderer interface

```csharp
public interface IRenderer
{
    void RenderFull(FullSnapshot snapshot);   // rebuild entire frame
    void RenderDelta(DeltaSnapshot snapshot); // apply changed cells only
}
```

### Delta tracking

`SnapshotBuilder` keeps a `_previousCells` dictionary keyed by `(mapId, x, y)`. Each frame it rebuilds every cell's `LayerStack` and compares it structurally to the previous frame. Only changed cells appear in the delta. The map ID in the key means a map transition automatically invalidates all cached cells.

---

## 12. YAML Schemas

### Engine-consumed schemas

The engine parses these shapes directly: system files, tilesets and maps.

#### systems/*.yaml

```yaml
on: event.name              # trigger event, required
failure_event: event.failed # emitted on any rule failure (optional)
rules:
  - check: rule_name        # registered rule function name
    source: door            # optional rule params (passed to ctx.RuleParam)
    on_fail:                # effects to run if this rule fails
      - emit: { ... }
config:
  xp_amount: 25             # static values available as $$xp_amount in effects
success_effects:            # effects run if all rules pass
  - emit: { ... }
  - set:  { ... }
```

#### tilesets.yaml

```yaml
- id: overworld             # string, required
  name: Overworld tileset
  tiles:
    - char: "."             # single ASCII character, required
      name: Grass           # string, required; becomes the tile layer's ArtId
      walkable: true        # bool, required
      on_enter:             # optional effect list
        - emit: { ... }
      on_interact:          # optional effect list
        - emit: { ... }
      # Any other field (sprite, color, ascii, ...) is passed through
      # untouched for games and clients to use.
```

#### maps.yaml

```yaml
- id: town_square           # string, required
  name: Town square         # string, required
  tileset: overworld        # tileset id, required
  grid: |                   # ASCII art grid, required
    ################
    #..............#
    ##.####.#######
  legend:
    ".": grass              # simple: character → tileset tile name
    ">A":                   # override: adds instance-specific fields
      tileset_tile: passage_down
      target_map: blacksmith_district
      target_x: 7
      target_y: 1
  npcs:
    - npc_id: innkeeper_harold
      x: 7
      y: 6
  items:
    - item_id: old_notice
      x: 7
      y: 2
      quantity: 1
  default_spawn:
    x: 7
    y: 10
```

### Example: game content schemas

The engine never reads these schemas. They show how a game might shape its own content. Every field is free-form apart from the required fields the game registers with `SchemaValidator`.

#### items.yaml

```yaml
- id: iron_sword           # string, required, unique
  name: Iron sword         # string, required
  type: weapon             # string, required (weapon|armor|consumable|material)
  description: ...         # string
  flavor: ...              # string — meta/snarky tooltip text
  sprite: path/to/img.png  # string — sprite client asset path
  slot: main_hand          # string — equipment slot
  stackable: false         # bool
  tradeable: true          # bool
  weight: 2.5              # float
  value: 120               # int — base gold value
  skill_requirement:
    skill: melee           # skill id
    level: 1               # minimum level to equip
  craft_requirement:
    skill: blacksmithing   # skill id
    level: 20              # minimum level to craft
  stats:
    attack: 12             # any float stat — fully dynamic
    defense: 0
    speed: 1.0
  use_effect:              # list of effect primitives (consumables only)
    - emit: { event: player.healed, payload: { amount: 25 } }
```

#### skills.yaml

```yaml
xp_curve:
  formula: exponential
  base: 100
  exponent: 1.15
level_cap: 99
milestone_levels: [10, 20, 30, 40, 50, 60, 70, 80, 90, 99]

skills:
  - id: blacksmithing        # string, required
    name: Blacksmithing      # string, required
    category: crafting       # string, required (crafting|magic|combat)
    description: ...
    flavor: ...
    icon: skills/icon.png
    xp_source: crafting_action  # crafting_action | combat_kill
    train_locations:
      - smithy               # list of building IDs
    training_cost:           # magic skills only
      material_id: mana_crystal
      amount_per_action: 1
    milestones:
      - level: 20
        label: Journeyman smith
        flavor: ...
        effects:             # list of effect primitives
          - add: { path: player.known_recipes, value: iron_sword }
          - emit: { event: base.worker_unlocked, payload: { worker: apprentice_smith } }
```

#### entities.yaml (client art, read by clients rather than the engine)

```yaml
- id: player                # string, required — matches LayerData.ArtId
  name: Player character
  color:
    fg: bright_white
    bg: black
  ascii: |                  # exactly 16 lines of exactly 16 characters
    ...
```

---

## 13. Contributor Patterns

Patterns are split by where the work happens. Engine work happens in this repository. Game and client work happens in a consuming project.

### In this repository (engine)

#### Adding or changing an engine component

1. Read the relevant section of this document first.
2. Keep game concepts out. If a change needs a word like "item", "skill" or "door", it belongs in a game project, or the engine needs a more generic primitive instead.
3. Cover the behaviour with tests in `Engine.Tests`. Where YAML is needed, use minimal fixtures under `Engine.Tests/Fixtures/`.
4. Update this document if the change alters a contract: a primitive, a YAML key the engine parses, an engine-owned state path, or a public API.

#### Writing test fixtures

- Fixtures are test-only. They are never shipped and never used as a game.
- Prefer neutral names (`widgets`, `test.event`, `flag_is_set`) over game-flavoured ones.
- Rule functions and built-ins that fixtures need live in the test project, not in `Engine/Engine/`.

### In a consuming game project

#### Adding a new content type

1. Create `content/thing.yaml` with `id` and any fields you need.
2. Register required fields during bootstrap: `validator.Require("things", "id", "name")`.
3. Load it during bootstrap: `content.LoadList("things", "content/thing.yaml")`.
4. Use `content.TryGet("things", id)` anywhere. No engine changes are needed.

#### Adding a new game system

1. Create `systems/my_system.yaml` with `on`, `rules` and `success_effects`.
2. Reference only rule names you have already registered.
3. `SystemLoader.LoadAll()` picks it up automatically. No C# changes are needed.

#### Adding a new rule

1. Write a static method in the game's rules code:
   ```csharp
   public static bool MyNewRule(RuleContext ctx)
   {
       var source = ctx.RuleParam<string>("source");
       var id     = ctx.EventValue($"{source}_id");
       var def    = ctx.GetDefinition(source + "s", id);
       // ... check something, return bool
   }
   ```
2. Register it during bootstrap:
   ```csharp
   rules.Register("my_new_rule", MyRuleClass.MyNewRule);
   ```
3. Use it in any system YAML:
   ```yaml
   - check: my_new_rule
     source: door
   ```

#### Adding a new built-in

Use a built-in when you need to both read state *and* execute effects, which a pure `bool` rule cannot do. Use them sparingly.

```csharp
executor.RegisterBuiltin("my_builtin", args =>
{
    var x = Convert.ToInt32(args["x"]);
    // read state, execute effects, emit events
});
```

Call it from YAML with `- call: { fn: my_builtin, args: { x: "$$target_x" } }`.

#### Adding a new map area

1. Add a tileset entry in `tilesets.yaml` if you need new tile types.
2. Add the map definition in `maps.yaml` with an ASCII grid and legend.
3. Add transition tiles in existing maps that point to your new map's ID.
4. Place NPCs and items in the `npcs` and `items` lists.
5. No C# changes are needed.

#### Adding a new renderer (client)

1. Implement `IRenderer` in the client project.
2. Get the engine's `SnapshotBuilder` from the game's bootstrap.
3. Call `BuildFull()` on map load and `BuildDelta()` each frame.
4. Resolve `LayerData.ArtId` against your own asset cache.
5. No engine changes are needed.

---

## 14. What Lives Where

### Engine C# (this repository)

- The four effect primitives (`set`, `add`, `emit`, `call`)
- Dot-path walking logic
- Event bus routing
- YAML parsing and schema validation
- Rule evaluation and built-in dispatch (not the rules or built-ins themselves)
- ASCII grid parsing and map transitions
- Snapshot building and delta computation
- The `IRenderer` interface (not its implementations)

### Game C# (consuming project)

- Rule function implementations (the actual boolean logic)
- Built-in function implementations
- Game-specific math, such as XP curves or damage formulas
- The bootstrap that registers rules, built-ins and schema requirements, and loads content

### Game YAML (consuming project)

- All content definitions (items, skills, maps, tilesets, NPCs, quests, and so on)
- All game system triggers, rule lists and success effects
- All tile behaviours (`on_enter`, `on_interact`)
- All map layouts, area connections, and NPC and item placements
- All tuning values and flavour text

### Client code (consuming project)

- `IRenderer` implementations
- Asset caches that resolve `ArtId`s
- Input handling that emits events onto the bus

### The grey area: rule params

Rule *names* are in YAML. Rule *logic* is in game C#. Rule *parameters* (like `source: door`) are in YAML and reach the rule through `ctx.RuleParam()`. This is intentional: the same rule function can work across different content types without any C# changes.

---

*This document reflects the engine's architecture as of the initial design phase. Update it when engine contracts change: primitives, parsed YAML keys, engine-owned state paths, or public APIs.*
