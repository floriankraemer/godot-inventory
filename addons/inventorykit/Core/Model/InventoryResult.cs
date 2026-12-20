using System;
using System.Collections.Generic;

namespace InventoryKit;

public enum InventoryError
{
    None = 0,
    NotFound,
    UnknownItem,
    NoSpace,
    Overweight,
    SlotRejected,
    ConstraintFailed,
    NotEnoughQuantity,
    InsufficientFunds,
    OutOfStock,
    Vetoed,
    InvalidArgument,
}

public enum ChangeKind { Added, Removed, Moved, QuantityChanged }

/// <summary>
/// One state change. <see cref="Quantity"/> is the stack's quantity after the change (0 for Removed);
/// <see cref="Delta"/> is the signed amount that changed.
/// </summary>
public sealed record InventoryChange(
    ChangeKind Kind,
    string ContainerId,
    string InstanceId,
    string DefinitionId,
    int Quantity,
    int Delta,
    Placement Placement,
    string? FromContainerId = null,
    Placement? FromPlacement = null);

/// <summary>Outcome of an inventory operation. Failed results carry no changes: nothing was modified.</summary>
public sealed class InventoryResult
{
    private static readonly IReadOnlyList<InventoryChange> NoChanges = Array.Empty<InventoryChange>();

    private InventoryResult(bool ok, InventoryError error, string detail, IReadOnlyList<InventoryChange> changes, int moved, int remaining, string? instanceId, ItemStack? removed)
    {
        Ok = ok; Error = error; Detail = detail; Changes = changes; Moved = moved; Remaining = remaining; InstanceId = instanceId; Removed = removed;
    }

    public bool Ok { get; }
    public InventoryError Error { get; }
    /// <summary>Human-readable reason (English, for logs and default UI). Games may map <see cref="Error"/> instead.</summary>
    public string Detail { get; }
    public IReadOnlyList<InventoryChange> Changes { get; }
    /// <summary>Units that were (or, for Can* checks, would be) added, moved or removed.</summary>
    public int Moved { get; }
    /// <summary>Units that did not fit (partial adds only).</summary>
    public int Remaining { get; }
    /// <summary>The main stack the operation produced or touched, if any.</summary>
    public string? InstanceId { get; }
    /// <summary>The stack taken out by a remove operation.</summary>
    public ItemStack? Removed { get; }

    public static InventoryResult Success(IReadOnlyList<InventoryChange>? changes = null, int moved = 0, int remaining = 0, string? instanceId = null, ItemStack? removed = null) =>
        new(true, InventoryError.None, "", changes ?? NoChanges, moved, remaining, instanceId, removed);

    public static InventoryResult Fail(InventoryError error, string detail) =>
        new(false, error, detail, NoChanges, 0, 0, null, null);

    /// <summary>A successful empty check, for constraints and rules that have nothing to object to.</summary>
    public static readonly InventoryResult Pass = Success();

    public override string ToString() => Ok ? $"ok (moved {Moved}, remaining {Remaining})" : $"{Error}: {Detail}";
}
