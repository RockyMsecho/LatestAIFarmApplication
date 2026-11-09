using FarmManagement.API.Data;
using FarmManagement.API.Models;
using Microsoft.EntityFrameworkCore;

namespace FarmManagement.API.Services;

/// <summary>
/// Implements "never delete, always reverse". A reversal posts a NEW ledger row
/// (Action = "Reversal") that points at the original, applies the opposite
/// quantity effect, and flags the original as reversed. Nothing is overwritten,
/// so reports can still show what happened, when, why and who did it.
///
/// Callers must run these methods inside a database transaction.
/// </summary>
public static class LedgerReversal
{
    public const string ReversalAction = "Reversal";

    /// <summary>Actions that change no quantity and therefore need no reversal when their source record is voided.</summary>
    private static bool HasNoQuantityEffect(FarmOperationTransaction tx) =>
        tx.Action is "Crop activity" or "Task created" or "Archived";

    /// <summary>
    /// Reverses one ledger row. Returns an error message when the reversal is not
    /// possible (nothing has been changed in that case), or null on success.
    /// </summary>
    public static async Task<string?> ReverseAsync(
        ApplicationDbContext db,
        User user,
        FarmOperationTransaction original,
        string reason,
        bool voidSourceRecord,
        CancellationToken ct)
    {
        if (original.ReversesTransactionId is not null)
            return "A reversal entry cannot itself be reversed.";
        if (original.IsReversed)
            return "This transaction has already been reversed.";

        var quantity = original.Quantity;
        var whole = (int)Math.Round(quantity, MidpointRounding.AwayFromZero);

        if (original.InventoryItemId is int itemId && original.Action != "Opening stock")
        {
            if (original.Action == "Stock in")
            {
                // Taking stock back out is only valid while that stock is still on hand.
                var changed = await db.InventoryItems
                    .Where(x => x.Id == itemId && x.FarmId == original.FarmId && x.Quantity >= quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity - quantity), ct);
                if (changed == 0)
                    return "Some of this stock has already been used, so the stock-in can't be reversed. Record a stock-out or waste instead.";
            }
            else
            {
                // Usage, stock-out and waste all deducted stock; put it back.
                await db.InventoryItems
                    .Where(x => x.Id == itemId && x.FarmId == original.FarmId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity + quantity), ct);
            }
        }
        else if (original.Module == "Crop" && original.RelatedRecordType == "CropPlanting" && original.RelatedRecordId is int plantingId)
        {
            var planting = await db.CropPlantings
                .FirstOrDefaultAsync(x => x.Id == plantingId && x.FarmId == original.FarmId, ct);
            if (planting is null) return "The planting for this entry no longer exists.";

            switch (original.Action)
            {
                case "Loss":
                    planting.CurrentCount = (planting.CurrentCount ?? 0) + whole;
                    ReopenPlanting(planting);
                    break;
                case "Harvest":
                    planting.CurrentCount = (planting.CurrentCount ?? 0) + whole;
                    planting.HarvestedCount = Math.Max(0, planting.HarvestedCount - whole);
                    ReopenPlanting(planting);
                    break;
                case "Complete":
                    if (planting.LifecycleStatus == "Completed")
                        planting.LifecycleStatus = (planting.CurrentCount ?? 0) > 0 ? "Active" : "Depleted";
                    break;
                default:
                    return $"\"{original.Action}\" can't be reversed. Use Set count to correct the plant count.";
            }
        }
        else if (original.Module == "Livestock" && original.RelatedRecordType == "LivestockBatch" && original.RelatedRecordId is int batchId)
        {
            var batch = await db.LivestockBatches
                .FirstOrDefaultAsync(x => x.Id == batchId && x.FarmId == original.FarmId, ct);
            if (batch is null) return "The livestock batch for this entry no longer exists.";

            switch (original.Action)
            {
                case "Mortality":
                case "Sale":
                case "Transfer":
                    batch.CurrentCount = (batch.CurrentCount ?? 0) + whole;
                    if (batch.CurrentCount > 0 && batch.LifecycleStatus is "Depleted" or "Transferred")
                        batch.LifecycleStatus = "Active";
                    break;
                case "Birth":
                    if ((batch.CurrentCount ?? 0) < whole)
                        return "The batch no longer has enough animals to undo this birth. Record the animals' fate first.";
                    batch.CurrentCount -= whole;
                    if (batch.CurrentCount == 0) batch.LifecycleStatus = "Depleted";
                    break;
                default:
                    return $"\"{original.Action}\" can't be reversed. Use Set count to correct the animal count.";
            }
        }
        else
        {
            return $"\"{original.Action}\" entries can't be reversed.";
        }

        db.FarmOperationTransactions.Add(new FarmOperationTransaction
        {
            FarmId = original.FarmId,
            Module = original.Module,
            Action = ReversalAction,
            Quantity = original.Quantity,
            Unit = original.Unit,
            OccurredAt = DateTime.UtcNow,
            RelatedRecordType = original.RelatedRecordType,
            RelatedRecordId = original.RelatedRecordId,
            InventoryItemId = original.InventoryItemId,
            ZoneId = original.ZoneId,
            SourceType = original.SourceType,
            SourceId = original.SourceId,
            ReversesTransactionId = original.Id,
            Reason = $"Reversal of #{original.Id} ({original.Action}): {reason}",
            PerformedBy = user.Name
        });
        original.IsReversed = true;

        if (voidSourceRecord)
            await VoidSourceAsync(db, user, original, reason, ct);

        return null;
    }

    /// <summary>
    /// Reverses every not-yet-reversed ledger row produced by one user-facing record
    /// (a crop activity, a livestock log, a harvest). Records created before the
    /// ledger links existed have no rows here and are simply voided by the caller.
    /// </summary>
    public static async Task<string?> ReverseForSourceAsync(
        ApplicationDbContext db,
        User user,
        string sourceType,
        int sourceId,
        string reason,
        CancellationToken ct)
    {
        var rows = await db.FarmOperationTransactions
            .Where(x => x.FarmId == user.FarmId && x.SourceType == sourceType && x.SourceId == sourceId
                        && !x.IsReversed && x.ReversesTransactionId == null)
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            if (HasNoQuantityEffect(row)) continue;
            var error = await ReverseAsync(db, user, row, reason, voidSourceRecord: false, ct);
            if (error is not null) return error;
        }

        return null;
    }

    public static void MarkVoided(IVoidable record, User user, string reason)
    {
        record.IsVoided = true;
        record.VoidedAt = DateTime.UtcNow;
        record.VoidedBy = user.Name;
        record.VoidReason = reason;
    }

    private static async Task VoidSourceAsync(
        ApplicationDbContext db, User user, FarmOperationTransaction tx, string reason, CancellationToken ct)
    {
        if (tx.SourceId is not int id || string.IsNullOrEmpty(tx.SourceType)) return;

        IVoidable? record = tx.SourceType switch
        {
            "CropActivity" => await db.CropActivities.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.FarmId == tx.FarmId, ct),
            "LivestockLog" => await db.LivestockLogs.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.FarmId == tx.FarmId, ct),
            "HarvestRecord" => await db.HarvestRecords.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.FarmId == tx.FarmId, ct),
            _ => null
        };

        if (record is { IsVoided: false })
            MarkVoided(record, user, reason);
    }

    private static void ReopenPlanting(CropPlanting planting)
    {
        if ((planting.CurrentCount ?? 0) > 0 && planting.LifecycleStatus is "Completed" or "Depleted")
            planting.LifecycleStatus = "Active";
    }
}
