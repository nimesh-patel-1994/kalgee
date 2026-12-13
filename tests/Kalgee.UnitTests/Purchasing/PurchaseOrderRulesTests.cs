using Kalgee.Domain.Purchasing;

namespace Kalgee.UnitTests.Purchasing;

/// <summary>Every action from every status, approval state and received flag (TS-025 step 2).</summary>
[Trait("Scenario", "BE-T-166")]
[Trait("Batch", "WB-2.1.1")]
public sealed class PurchaseOrderRulesTests
{
    [Fact]
    public void OnlyTheListedTransitionsAreAllowed()
    {
        var openDraft = new[] { "Draft/None", "Draft/Rejected" };
        var allowed = new Dictionary<PurchaseOrderAction, string[]>
        {
            [PurchaseOrderAction.Edit] = [.. openDraft.SelectMany(Both)],
            [PurchaseOrderAction.Submit] = [.. openDraft.SelectMany(Both)],
            [PurchaseOrderAction.Approve] = [.. Both("Draft/Pending")],
            [PurchaseOrderAction.Reject] = [.. Both("Draft/Pending")],
            // Approved orders are cancelled only while nothing is received.
            [PurchaseOrderAction.Cancel] = [.. openDraft.SelectMany(Both), .. Enum.GetNames<PurchaseOrderApproval>().Select(a => $"Approved/{a}/False")],
            [PurchaseOrderAction.Receive] = [.. Enum.GetNames<PurchaseOrderApproval>().SelectMany(a => Both($"Approved/{a}").Concat(Both($"PartlyReceived/{a}")))],
        };

        foreach (var action in Enum.GetValues<PurchaseOrderAction>())
        {
            var actual =
                from status in Enum.GetValues<PurchaseOrderStatus>()
                from approval in Enum.GetValues<PurchaseOrderApproval>()
                from received in new[] { false, true }
                where PurchaseOrderRules.Allows(action, status, approval, received)
                select $"{status}/{approval}/{received}";
            Assert.Equal(allowed[action].Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        }

        Assert.False(PurchaseOrderRules.Allows((PurchaseOrderAction)99, PurchaseOrderStatus.Draft, PurchaseOrderApproval.None, false));
    }

    private static IEnumerable<string> Both(string state) => [$"{state}/False", $"{state}/True"];
}
