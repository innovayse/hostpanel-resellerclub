using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>What the transfer order reveals when it is printed.</summary>
public sealed class ResellerClubTransferOrderTests
{
    /// <summary>The authorization code is a secret, so the printed form masks it and keeps the rest.</summary>
    [Fact]
    public void ToString_MasksTheAuthorizationCode()
    {
        var order = new ResellerClubTransferOrder(
            "moved.example.test",
            "Sample-Auth-9001",
            true,
            "11",
            new ResellerClubContactIds("22", "23", "24", "25"));

        var text = order.ToString();

        Assert.DoesNotContain("Sample-Auth-9001", text, StringComparison.Ordinal);
        Assert.Contains("moved.example.test", text, StringComparison.Ordinal);
        Assert.Contains("CustomerId = 11", text, StringComparison.Ordinal);
        Assert.Contains("Administrative = 23", text, StringComparison.Ordinal);
    }
}
