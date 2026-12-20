# InventoryKit: project rules (binding)

InventoryKit is a game-agnostic inventory library for C#, with adapters for Godot 4.8 (.NET).

## Architecture
- `addons/inventorykit/Core` (namespace `InventoryKit`) is pure C#: no `using Godot`, no `System.IO`. It is compiled
  into the xUnit project. Persistence goes through `IInventoryStore` / `IInventorySerializer`.
- `addons/inventorykit/Persistence.FileSystem` is the only place that uses `System.IO`.
- `addons/inventorykit/Godot` (namespace `InventoryKit.Godot`) and `Godot/Ui` (`InventoryKit.Godot.Ui`) adapt the core to
  Godot. They never import `System.IO` (games may alias it away) and keep logic thin: rules live in Core.
- Every file declares its `using` lines explicitly; do not rely on implicit usings (host projects differ).
- No reference to any specific game anywhere (code, docs, demo).
- Contracts: `Core/Model`, `Core/Layouts/ILayout.cs`, `Core/Constraints/*Constraint*.cs`, `Core/Trade/ITransferRule.cs`,
  `Core/Persistence/*`. Change them deliberately.
- Unlimited means null (or 0 for `MaxStack`). Every operation is atomic: validate, then mutate; failure changes nothing.

## Testing
- Pure code: `dotnet test tests/InventoryKit.Tests` (xUnit).
- Godot code: `dotnet build InventoryKit.csproj`, then
  `<godot 4.8 console exe> --headless --path . res://tests/godot/run_tests.tscn`.
