namespace Kalgee.Domain.Purchasing;

public enum PurchaseOrderAction
{
    Edit,
    Submit,
    Approve,
    Reject,
    Cancel,
    Receive,
}

/// <summary>The allowed transitions of a purchase order (TS-025 step 2).</summary>
public static class PurchaseOrderRules
{
    public static bool Allows(PurchaseOrderAction action, PurchaseOrderStatus status, PurchaseOrderApproval approval, bool anyReceived)
    {
        var openDraft = status == PurchaseOrderStatus.Draft && approval != PurchaseOrderApproval.Pending;
        return action switch
        {
            PurchaseOrderAction.Edit or PurchaseOrderAction.Submit => openDraft,
            PurchaseOrderAction.Approve or PurchaseOrderAction.Reject => status == PurchaseOrderStatus.Draft && approval == PurchaseOrderApproval.Pending,
            PurchaseOrderAction.Cancel => openDraft || (status == PurchaseOrderStatus.Approved && !anyReceived),
            PurchaseOrderAction.Receive => status is PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartlyReceived,
            _ => false,
        };
    }
}
