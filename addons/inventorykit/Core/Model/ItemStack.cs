using System;

namespace InventoryKit;

/// <summary>
/// One or more units of one item kind, as held by a container. Has a stable <see cref="InstanceId"/> so UIs,
/// saves and network messages can refer to it. Quantity changes only through <see cref="InventoryOps"/>.
/// </summary>
public sealed class ItemStack
{
    public ItemStack(string definitionId, int quantity = 1, string? instanceId = null, PropertyBag? data = null)
    {
        if (string.IsNullOrWhiteSpace(definitionId)) throw new ArgumentException("Definition id must not be empty.", nameof(definitionId));
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least 1.");
        DefinitionId = definitionId;
        Quantity = quantity;
        InstanceId = string.IsNullOrEmpty(instanceId) ? NewId() : instanceId;
        Data = data ?? new PropertyBag();
    }

    public string InstanceId { get; }
    public string DefinitionId { get; }
    public int Quantity { get; internal set; }

    /// <summary>Per-instance data (durability, charges, enchantments, ...).</summary>
    public PropertyBag Data { get; }

    /// <summary>Copy with the same instance id and data.</summary>
    public ItemStack Clone() => new(DefinitionId, Quantity, InstanceId, Data.Clone());

    /// <summary>Copy with a fresh instance id (used when a stack is split or bought from infinite stock).</summary>
    public ItemStack CloneWithNewId(int quantity) => new(DefinitionId, quantity, null, Data.Clone());

    public static string NewId() => Guid.NewGuid().ToString("N");

    public override string ToString() => $"{DefinitionId} x{Quantity} ({InstanceId})";
}
