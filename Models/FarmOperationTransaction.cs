namespace FarmManagement.API.Models;

public class FarmOperationTransaction
{
    public int Id { get; set; }
    public int FarmId { get; set; }
    public Farm? Farm { get; set; }
    public string Module { get; set; } = "";
    public string Action { get; set; } = "";
    public string? RelatedRecordType { get; set; }
    public int? RelatedRecordId { get; set; }
    public int? InventoryItemId { get; set; }
    public InventoryItem? InventoryItem { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
    public DateTime OccurredAt { get; set; }
    public string? Reason { get; set; }
    public string? Destination { get; set; }
    public string PerformedBy { get; set; } = "";
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Optional growing zone the movement relates to (e.g. where fertilizer was applied).</summary>
    public int? ZoneId { get; set; }

    /// <summary>The user-facing record that produced this row (CropActivity, LivestockLog, HarvestRecord...).</summary>
    public string? SourceType { get; set; }
    public int? SourceId { get; set; }

    /// <summary>Set on a reversal row: the original transaction it cancels out.</summary>
    public int? ReversesTransactionId { get; set; }

    /// <summary>Set on the original once a reversal has been posted, so it cannot be reversed twice.</summary>
    public bool IsReversed { get; set; }
}
