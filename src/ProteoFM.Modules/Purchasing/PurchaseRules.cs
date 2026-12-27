using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Purchasing;

public enum PurchaseOrderAction
{
    Change,
    Submit,

    /// <summary>Approve or reject.</summary>
    Decide,

    /// <summary>Open a new version. The one before it stays with its decision.</summary>
    Revise,
    Send,

    /// <summary>Write down what the vendor said.</summary>
    RecordAnswer,
    Receive,

    /// <summary>Cancel what has not arrived.</summary>
    Cancel,
}

/// <summary>Which step an order can take in which state (ADR-0067).</summary>
public static class PurchaseRules
{
    /// <param name="state">The state of the order.</param>
    /// <param name="action">The step.</param>
    /// <param name="anythingReceived">Whether goods of the order lie in the store.</param>
    public static bool Allows(PurchaseOrderState state, PurchaseOrderAction action, bool anythingReceived = false) =>
        action switch
        {
            PurchaseOrderAction.Change or PurchaseOrderAction.Submit => state == PurchaseOrderState.Draft,
            PurchaseOrderAction.Decide => state == PurchaseOrderState.Submitted,
            PurchaseOrderAction.Revise => !anythingReceived && state is PurchaseOrderState.Rejected
                or PurchaseOrderState.Approved or PurchaseOrderState.Sent or PurchaseOrderState.Accepted
                or PurchaseOrderState.Declined,
            PurchaseOrderAction.Send => state == PurchaseOrderState.Approved,
            PurchaseOrderAction.RecordAnswer or PurchaseOrderAction.Receive => state is PurchaseOrderState.Sent
                or PurchaseOrderState.Accepted or PurchaseOrderState.PartlyReceived,
            PurchaseOrderAction.Cancel => state is not (PurchaseOrderState.Received or PurchaseOrderState.Closed),
            _ => false,
        };

    /// <summary>Whether this answer fits the state. Null for an answer that changes nothing but the history.</summary>
    /// <returns>The state after the answer.</returns>
    public static PurchaseOrderState? After(PurchaseOrderState state, PurchaseUpdateKind answer) => (state, answer) switch
    {
        (PurchaseOrderState.Sent, PurchaseUpdateKind.Accepted) => PurchaseOrderState.Accepted,
        (PurchaseOrderState.Sent or PurchaseOrderState.Accepted, PurchaseUpdateKind.Declined) => PurchaseOrderState.Declined,
        (PurchaseOrderState.Accepted or PurchaseOrderState.PartlyReceived, PurchaseUpdateKind.Shipped) => state,
        _ => null,
    };

    /// <summary>The state that follows from what lies in the store.</summary>
    public static PurchaseOrderState AfterReceipt(bool anythingReceived, bool everythingReceived, bool wasAccepted) =>
        everythingReceived
            ? PurchaseOrderState.Received
            : anythingReceived
                ? PurchaseOrderState.PartlyReceived
                : wasAccepted ? PurchaseOrderState.Accepted : PurchaseOrderState.Sent;
}

internal static class PurchaseRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>The step does not fit the state of the order or of the request.</summary>
    public static RejectedException WrongStatus() => new(RejectionKind.Conflict, "purchase.wrong_status");

    /// <summary>Nobody decides about an order that they wrote or submitted.</summary>
    public static RejectedException OwnOrder() => new(RejectionKind.Forbidden, "purchase.own_order");

    /// <summary>Goods and answers belong to the version that was approved and sent, never to an earlier one.</summary>
    public static RejectedException OutdatedVersion() => new(RejectionKind.Conflict, "purchase.outdated_version");

    public static RejectedException MoreThanOrdered() => new(RejectionKind.Conflict, "purchase.more_than_ordered");

    /// <summary>More goes back than is left of the receipt.</summary>
    public static RejectedException MoreThanReceived() => new(RejectionKind.Conflict, "purchase.more_than_received");

    /// <summary>The offer has ended, has not begun or was withdrawn.</summary>
    public static RejectedException OfferExpired() => new(RejectionKind.Conflict, "purchase.offer_expired");

    /// <summary>Another request or order already covers what is missing.</summary>
    public static RejectedException AlreadyRequested() => new(RejectionKind.Conflict, "purchase.already_requested");

    /// <summary>Another order took the request, or it was cancelled.</summary>
    public static RejectedException RequestTaken() => new(RejectionKind.Conflict, "purchase.request_taken");

    public static RejectedException CategoryTaken() => new(RejectionKind.Conflict, "purchase.category_taken");

    public static void RequireVersion(int present, int known)
    {
        if (present != known)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }
}
