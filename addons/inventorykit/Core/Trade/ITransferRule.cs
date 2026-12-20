namespace InventoryKit;

/// <summary>
/// A pending move between two containers, shared by all transfer rules of one <see cref="InventoryOps.TryMove"/>.
/// Rules may set <see cref="CopyInsteadOfMove"/> / <see cref="ConsumeAtTarget"/> during <see cref="ITransferRule.Check"/>.
/// </summary>
public sealed class TransferContext
{
    public TransferContext(ItemContainer from, ItemContainer to, ItemStack stack, ItemDefinition definition, int quantity, Placement placement, Wallet? wallet)
    {
        From = from; To = to; Stack = stack; Definition = definition; Quantity = quantity; Placement = placement; Wallet = wallet;
    }

    public ItemContainer From { get; }
    public ItemContainer To { get; }
    /// <summary>The source stack (not modified yet).</summary>
    public ItemStack Stack { get; }
    public ItemDefinition Definition { get; }
    public int Quantity { get; }
    public Placement Placement { get; }
    /// <summary>Wallet from <see cref="MoveOptions.Wallet"/>, if given.</summary>
    public Wallet? Wallet { get; }

    /// <summary>Leave the source untouched and add a fresh copy at the target (e.g. infinite shop stock).</summary>
    public bool CopyInsteadOfMove { get; set; }
    /// <summary>Take from the source but add nothing at the target (e.g. selling to a shop that already stocks it without limit).</summary>
    public bool ConsumeAtTarget { get; set; }

    public bool IsWithinOneContainer => ReferenceEquals(From, To);
}

/// <summary>
/// Hook on moves between containers: veto, alter (copy/consume) or attach side effects such as payment.
/// <see cref="Check"/> runs before anything changes and must not mutate state; <see cref="Apply"/> runs once after the
/// move succeeded and must not fail (everything it needs was verified in Check).
/// </summary>
public interface ITransferRule
{
    InventoryResult Check(TransferContext context);
    void Apply(TransferContext context);
}
