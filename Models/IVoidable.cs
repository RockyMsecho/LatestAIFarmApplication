namespace FarmManagement.API.Models;

/// <summary>
/// Records that are never physically deleted. "Removing" one marks it voided
/// (who / when / why) and - where the record had a quantity effect - posts a
/// reversing ledger transaction. A global query filter hides voided rows from
/// normal reads, so existing screens keep working while history is preserved.
/// </summary>
public interface IVoidable
{
    bool IsVoided { get; set; }
    DateTime? VoidedAt { get; set; }
    string? VoidedBy { get; set; }
    string? VoidReason { get; set; }
}
