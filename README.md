# TIGE
TIGE Isn't a Game Engine

A data-driven, tile-based game engine written in C#. Games are defined in YAML (content, event-driven systems, maps) plus a small set of registered rule functions. The engine produces render snapshots of raw IDs, which any client can draw.

This repository contains **only the engine**. Games and clients live in separate projects that reference it. Any game-like code here exists only as test fixtures.

See [Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md) for the design.

## Build

Requires the .NET 10 SDK.

```bash
dotnet build Engine/Engine.sln
dotnet test Engine/Engine.sln
```
