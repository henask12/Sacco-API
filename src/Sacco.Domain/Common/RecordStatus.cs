namespace Sacco.Domain.Common;

/// <summary>Lifecycle of a settings record (docs/02 §1): stored and sent as PENDING_APPROVAL, ACTIVE, INACTIVE.</summary>
public enum RecordStatus
{
    /// <summary>Created, waiting for a second person's approval.</summary>
    PendingApproval,

    /// <summary>In use.</summary>
    Active,

    /// <summary>Kept for history, not offered for new use.</summary>
    Inactive,
}
