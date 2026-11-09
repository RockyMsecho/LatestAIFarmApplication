using FarmManagement.API.Authorization;
using FarmManagement.API.Common;
using FarmManagement.API.Data;
using FarmManagement.API.DTOs;
using FarmManagement.API.Models;
using FarmManagement.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FarmManagement.API.Controllers;

[ApiController]
[Route("api/Operations")]
[Authorize(Policy = Permissions.OperationsView)]
public class OperationTransactionsController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public OperationTransactionsController(ApplicationDbContext db) => _db = db;

    [HttpGet("inventory/transactions")]
    public async Task<IActionResult> GetInventoryTransactions(CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();

        var rows = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == user.FarmId && (x.Module == "Inventory" || x.InventoryItemId != null))
            .OrderByDescending(x => x.OccurredAt)
            .Take(200)
            .ToListAsync(ct);
        return Ok(rows);
    }

    [HttpPost("inventory/transactions")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> MoveInventory(InventoryMovementDto request, CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        if (request.Quantity <= 0) return BadRequest(new { message = "Quantity must be greater than 0." });
        if (request.Type is not ("Stock in" or "Stock out" or "Waste"))
            return BadRequest(new { message = "Choose Stock in, Stock out or Waste." });
        if (request.Type != "Stock in" && string.IsNullOrWhiteSpace(request.Reference))
            return BadRequest(new { message = request.Type == "Waste"
                ? "Say what was wasted or lost (spoiled, expired, damaged, stolen...)."
                : "A reason or destination is required for stock out." });

        var item = await _db.InventoryItems.AsNoTracking()
            .Where(x => x.Id == request.InventoryItemId && x.FarmId == user.FarmId)
            .Select(x => new { x.Id, x.Unit })
            .FirstOrDefaultAsync(ct);
        if (item is null) return NotFound(new { message = "Inventory item not found." });

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var delta = request.Type == "Stock in" ? request.Quantity : -request.Quantity;
        var query = _db.InventoryItems.Where(x => x.Id == item.Id && x.FarmId == user.FarmId);
        if (delta < 0) query = query.Where(x => x.Quantity >= request.Quantity);
        var changed = await query.ExecuteUpdateAsync(
            setters => setters.SetProperty(x => x.Quantity, x => x.Quantity + delta), ct);
        if (changed == 0)
        {
            await transaction.RollbackAsync(ct);
            return BadRequest(new { message = "Not enough stock available." });
        }

        var record = NewTransaction(user, "Inventory", request.Type, request.Quantity,
            item.Unit, request.Date, "InventoryItem", item.Id, item.Id,
            request.Reference, null, request.Notes);
        _db.FarmOperationTransactions.Add(record);
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(record);
    }

    [HttpGet("crops/transactions")]
    public async Task<IActionResult> GetCropTransactions(CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        var rows = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == user.FarmId && x.Module == "Crop")
            .OrderByDescending(x => x.OccurredAt)
            .Take(200)
            .ToListAsync(ct);
        return Ok(rows);
    }

    [HttpPost("crops/plantings/events")]
    [Authorize(Policy = Permissions.CropRecord)]
    public async Task<IActionResult> RecordCropEvent(CropLifecycleEventDto request, CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();

        await using var transactionScope = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var planting = await _db.CropPlantings.FirstOrDefaultAsync(
            x => x.Id == request.PlantingId && x.FarmId == user.FarmId, ct);
        if (planting is null) return NotFound(new { message = "Planting not found." });
        if (planting.LifecycleStatus != "Active" && request.Action != "Set count")
            return BadRequest(new { message = "This planting is already closed. Reopen it with Set count before recording another event." });

        if (request.Action == "Complete")
        {
            planting.LifecycleStatus = "Completed";
        }
        else if (request.Action == "Set count")
        {
            if (request.Quantity < 0) return BadRequest(new { message = "Plant count cannot be negative." });
            planting.InitialCount ??= request.Quantity;
            planting.CurrentCount = request.Quantity;
            planting.LifecycleStatus = request.Quantity == 0 ? "Depleted" : "Active";
        }
        else if (request.Action is "Loss" or "Harvest")
        {
            if (request.Quantity <= 0) return BadRequest(new { message = "Plant quantity must be greater than 0." });
            if (planting.CurrentCount is null) return BadRequest(new { message = "Set the current plant count before recording loss or harvest." });
            if (request.Quantity > planting.CurrentCount) return BadRequest(new { message = "Event quantity exceeds the current plant count." });
            if (request.Action == "Harvest" && (request.Yield is null or <= 0 || string.IsNullOrWhiteSpace(request.YieldUnit)))
                return BadRequest(new { message = "Harvest yield and unit are required." });

            planting.CurrentCount -= request.Quantity;
            if (request.Action == "Harvest") planting.HarvestedCount += request.Quantity;
            if (planting.CurrentCount == 0)
                planting.LifecycleStatus = request.Action == "Harvest" ? "Completed" : "Depleted";
        }
        else
        {
            return BadRequest(new { message = "Choose Loss, Harvest, Complete, or Set count." });
        }

        var transaction = NewTransaction(user, "Crop", request.Action,
            request.Action == "Complete" ? 0 : request.Quantity, "plants", request.Date,
            "CropPlanting", planting.Id, null, request.Reason, null,
            request.Action == "Harvest" ? $"Yield: {request.Yield} {request.YieldUnit}" : null);
        _db.FarmOperationTransactions.Add(transaction);

        HarvestRecord? harvestRecord = null;
        if (request.Action == "Harvest")
        {
            harvestRecord = new HarvestRecord
            {
                FarmId = user.FarmId.Value,
                Crop = planting.Crop,
                Field = planting.Field,
                Date = request.Date,
                Quantity = request.Yield!.Value,
                Unit = request.YieldUnit!.Trim()
            };
            _db.HarvestRecords.Add(harvestRecord);
        }

        await _db.SaveChangesAsync(ct);
        if (harvestRecord is not null)
        {
            // Link the ledger row to the harvest record so voiding the record restores the plants.
            transaction.SourceType = "HarvestRecord";
            transaction.SourceId = harvestRecord.Id;
            await _db.SaveChangesAsync(ct);
        }
        await transactionScope.CommitAsync(ct);
        return Ok(new { planting, transaction });
    }

    [HttpGet("livestock/transactions")]
    public async Task<IActionResult> GetLivestockTransactions(CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        var rows = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == user.FarmId && x.Module == "Livestock")
            .OrderByDescending(x => x.OccurredAt)
            .Take(200)
            .ToListAsync(ct);
        return Ok(rows);
    }

    [HttpPost("livestock/events")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> RecordLivestockEvent(LivestockCountEventDto request, CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();

        await using var transactionScope = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var batch = await _db.LivestockBatches.FirstOrDefaultAsync(
            x => x.Id == request.BatchId && x.FarmId == user.FarmId, ct);
        if (batch is null) return NotFound(new { message = "Livestock batch not found." });
        if (batch.LifecycleStatus != "Active" && request.Action != "Set count")
            return BadRequest(new { message = "This batch is closed. Reopen it with Set count before recording another event." });

        if (request.Action == "Set count")
        {
            if (request.Quantity < 0) return BadRequest(new { message = "Livestock count cannot be negative." });
            batch.InitialCount ??= request.Quantity;
            batch.CurrentCount = request.Quantity;
            batch.LifecycleStatus = request.Quantity == 0 ? "Depleted" : "Active";
        }
        else if (request.Action == "Birth")
        {
            if (request.Quantity <= 0) return BadRequest(new { message = "Birth count must be greater than 0." });
            batch.CurrentCount ??= 0;
            batch.CurrentCount += request.Quantity;
            batch.LifecycleStatus = "Active";
        }
        else if (request.Action is "Mortality" or "Sale" or "Transfer")
        {
            if (request.Quantity <= 0) return BadRequest(new { message = "Event count must be greater than 0." });
            if (batch.CurrentCount is null) return BadRequest(new { message = "Set the current livestock count before recording this event." });
            if (request.Quantity > batch.CurrentCount) return BadRequest(new { message = "Event count exceeds the current batch size." });
            if (request.Action == "Transfer" && string.IsNullOrWhiteSpace(request.Destination))
                return BadRequest(new { message = "Transfer destination is required." });

            batch.CurrentCount -= request.Quantity;
            if (batch.CurrentCount == 0)
                batch.LifecycleStatus = request.Action == "Transfer" ? "Transferred" : "Depleted";
        }
        else
        {
            return BadRequest(new { message = "Choose Birth, Mortality, Sale, Transfer, or Set count." });
        }

        var transaction = NewTransaction(user, "Livestock", request.Action, request.Quantity,
            "animals", request.Date, "LivestockBatch", batch.Id, null,
            request.Notes, request.Destination, null);
        _db.FarmOperationTransactions.Add(transaction);
        var eventLog = new LivestockLog
        {
            FarmId = user.FarmId.Value,
            Type = request.Action,
            Text = $"{request.Quantity} {request.Action.ToLowerInvariant()} — {batch.Name}" +
                   (string.IsNullOrWhiteSpace(request.Destination) ? "" : $" to {request.Destination}"),
            Who = user.Name,
            CreatedAt = request.Date
        };
        _db.LivestockLogs.Add(eventLog);
        await _db.SaveChangesAsync(ct);
        transaction.SourceType = "LivestockLog";
        transaction.SourceId = eventLog.Id;
        await _db.SaveChangesAsync(ct);
        await transactionScope.CommitAsync(ct);
        return Ok(new { batch, transaction });
    }

    [HttpPost("livestock/feed-usage")]
    [Authorize(Policy = Permissions.LivestockRecord)]
    public async Task<IActionResult> RecordFeedUsage(LivestockFeedUsageDto request, CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        if (request.Quantity <= 0) return BadRequest(new { message = "Feed quantity must be greater than 0." });

        var batch = await _db.LivestockBatches.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == request.BatchId && x.FarmId == user.FarmId && x.LifecycleStatus == "Active", ct);
        if (batch is null) return NotFound(new { message = "Active livestock batch not found." });
        var item = await _db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == request.InventoryItemId && x.FarmId == user.FarmId, ct);
        if (item is null) return NotFound(new { message = "Feed inventory item not found." });

        await using var transactionScope = await _db.Database.BeginTransactionAsync(ct);
        var changed = await _db.InventoryItems
            .Where(x => x.Id == item.Id && x.FarmId == user.FarmId && x.Quantity >= request.Quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Quantity, x => x.Quantity - request.Quantity), ct);
        if (changed == 0)
        {
            await transactionScope.RollbackAsync(ct);
            return BadRequest(new { message = "Not enough feed stock available." });
        }

        _db.InventoryUsages.Add(new InventoryUsage
        {
            FarmId = user.FarmId.Value,
            Item = item.Item,
            Quantity = request.Quantity,
            Unit = item.Unit,
            UsedFor = request.UsedFor,
            Who = user.Name,
            CreatedAt = request.Date
        });
        var ledger = NewTransaction(user, "Livestock", "Feed used", request.Quantity,
            item.Unit, request.Date, "LivestockBatch", batch.Id, item.Id,
            request.UsedFor, batch.Name, $"Inventory item: {item.Item}");
        _db.FarmOperationTransactions.Add(ledger);
        var feedLog = new LivestockLog
        {
            FarmId = user.FarmId.Value,
            Type = "Feed",
            Text = $"{request.Quantity} {item.Unit} {item.Item} used for {batch.Name}: {request.UsedFor}",
            Who = user.Name,
            CreatedAt = request.Date
        };
        _db.LivestockLogs.Add(feedLog);

        await _db.SaveChangesAsync(ct);
        ledger.SourceType = "LivestockLog";
        ledger.SourceId = feedLog.Id;
        await _db.SaveChangesAsync(ct);
        await transactionScope.CommitAsync(ct);
        return Ok(ledger);
    }

    /// <summary>
    /// Cancels one ledger entry by posting a reversing entry (the original is kept and flagged).
    /// Works for stock-in/out/waste/usage, crop loss/harvest/complete and livestock
    /// mortality/sale/transfer/birth. If the entry came from a record (activity, log, harvest),
    /// that record is voided too so lists and ledger stay consistent.
    /// </summary>
    [HttpPost("transactions/{id:int}/reverse")]
    public async Task<IActionResult> ReverseTransaction(
        int id, ReverseTransactionDto request, [FromServices] IAuthorizationService authorization, CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        if (string.IsNullOrWhiteSpace(request?.Reason))
            return BadRequest(new { message = "A reason is required to reverse a transaction." });
        var reason = request.Reason.Trim();
        if (reason.Length > 500) reason = reason[..500];

        var original = await _db.FarmOperationTransactions
            .FirstOrDefaultAsync(x => x.Id == id && x.FarmId == user.FarmId, ct);
        if (original is null) return NotFound(new { message = "Transaction not found." });

        var policy = original.InventoryItemId is not null || original.Module == "Inventory" ? Permissions.InventoryManage
            : original.Module == "Crop" ? Permissions.CropManage
            : Permissions.LivestockManage;
        var allowed = await authorization.AuthorizeAsync(User, policy);
        if (!allowed.Succeeded) return Forbid();

        await using var scope = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var error = await LedgerReversal.ReverseAsync(_db, user, original, reason, voidSourceRecord: true, ct);
        if (error is not null)
        {
            await scope.RollbackAsync(ct);
            return Conflict(new { message = error });
        }

        await _db.SaveChangesAsync(ct);
        await scope.CommitAsync(ct);
        return Ok(new { message = "Transaction reversed. The original entry is kept for auditing.", transactionId = id });
    }

    /// <summary>Per planting: Starting plants -> losses -> harvested -> adjustments -> current plants (net of reversals).</summary>
    [HttpGet("crops/summary")]
    public async Task<IActionResult> GetCropSummary(CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        var farmId = user.FarmId.Value;

        var plantings = await _db.CropPlantings.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.LifecycleStatus != "Archived").ToListAsync(ct);
        var rows = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.Module == "Crop" && x.RelatedRecordType == "CropPlanting"
                        && x.RelatedRecordId != null && !x.IsReversed && x.ReversesTransactionId == null)
            .ToListAsync(ct);

        var summary = plantings.Select(p =>
        {
            var mine = rows.Where(x => x.RelatedRecordId == p.Id).ToList();
            var losses = (int)mine.Where(x => x.Action == "Loss").Sum(x => x.Quantity);
            var harvested = (int)mine.Where(x => x.Action == "Harvest").Sum(x => x.Quantity);
            var starting = p.InitialCount;
            var current = p.CurrentCount;
            // Anything not explained by losses/harvests is a manual "Set count" correction.
            int? adjustments = starting is null || current is null ? null : current - (starting - losses - harvested);
            return new
            {
                plantingId = p.Id, crop = p.Crop, field = p.Field, lifecycleStatus = p.LifecycleStatus,
                harvestStatus = p.HarvestStatus, startingCount = starting, losses, harvested,
                adjustments, currentCount = current
            };
        }).ToList();
        return Ok(new { summary });
    }

    /// <summary>Per batch: Starting animals + births - mortality - sales - transfers + adjustments = current (net of reversals).</summary>
    [HttpGet("livestock/summary")]
    public async Task<IActionResult> GetLivestockSummary(CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        var farmId = user.FarmId.Value;

        var batches = await _db.LivestockBatches.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.LifecycleStatus != "Archived").ToListAsync(ct);
        var rows = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.Module == "Livestock" && x.RelatedRecordType == "LivestockBatch"
                        && x.RelatedRecordId != null && !x.IsReversed && x.ReversesTransactionId == null)
            .ToListAsync(ct);

        var summary = batches.Select(b =>
        {
            var mine = rows.Where(x => x.RelatedRecordId == b.Id).ToList();
            int Total(string action) => (int)mine.Where(x => x.Action == action).Sum(x => x.Quantity);
            var births = Total("Birth");
            var mortality = Total("Mortality");
            var sales = Total("Sale");
            var transfers = Total("Transfer");
            var starting = b.InitialCount;
            var current = b.CurrentCount;
            int? adjustments = starting is null || current is null
                ? null
                : current - (starting + births - mortality - sales - transfers);
            return new
            {
                batchId = b.Id, name = b.Name, lifecycleStatus = b.LifecycleStatus,
                startingCount = starting, births, mortality, sales, transfers, adjustments, currentCount = current
            };
        }).ToList();
        return Ok(new { summary });
    }

    private async Task<User?> CurrentUser(CancellationToken ct) => await User.GetCurrentUserAsync(_db, ct);

    private static IActionResult NoFarm() => new BadRequestObjectResult(
        new { message = "The current user is not connected to a farm." });

    private static FarmOperationTransaction NewTransaction(
        User user,
        string module,
        string action,
        decimal quantity,
        string unit,
        DateTime occurredAt,
        string? relatedType,
        int? relatedId,
        int? inventoryItemId,
        string? reason,
        string? destination,
        string? notes) => new()
    {
        FarmId = user.FarmId!.Value,
        Module = module,
        Action = action,
        Quantity = quantity,
        Unit = unit,
        OccurredAt = occurredAt,
        RelatedRecordType = relatedType,
        RelatedRecordId = relatedId,
        InventoryItemId = inventoryItemId,
        Reason = reason,
        Destination = destination,
        PerformedBy = user.Name,
        Notes = notes
    };
}