using Xunit;

namespace InventoryKit.Tests;

public class SmokeTests
{
    [Fact]
    public void Placement_default_is_auto() => Assert.Equal(PlacementKind.Auto, default(Placement).Kind);
}
