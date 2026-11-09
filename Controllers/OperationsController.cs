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
[Route("api/[controller]")]
[Authorize(Policy = Permissions.OperationsView)]
public class OperationsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    public OperationsController(ApplicationDbContext db) => _db = db;

    private async Task<User?> CurrentUser(CancellationToken ct) => await User.GetCurrentUserAsync(_db, ct);
    private static IActionResult NoFarm() => new BadRequestObjectResult(new { message = "The current user is not connected to a farm." });

    [HttpGet("activity-trend")]
    public async Task<IActionResult> GetActivityTrend([FromQuery] int days = 14, CancellationToken ct = default)
    {
        var u = await CurrentUser(ct);
        if (u is null) return Unauthorized();
        if (!u.FarmId.HasValue) return NoFarm();

        days = Math.Clamp(days, 7, 31);
        var endDate = DateTime.UtcNow.Date;
        var startDate = endDate.AddDays(-(days - 1));
        var farmId = u.FarmId.Value;

        var cropActivityDates = await _db.CropActivities.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.CreatedAt >= startDate)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var livestockLogDates = await _db.LivestockLogs.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.CreatedAt >= startDate)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var inventoryUsageDates = await _db.InventoryUsages.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.CreatedAt >= startDate)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var taskDates = await _db.FarmTasks.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.CreatedAt >= startDate)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var taskHistoryDates = await _db.TaskHistories.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.CreatedAt >= startDate)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var transactionDates = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.OccurredAt >= startDate &&
                                ((x.Module == "Crop" && x.RelatedRecordType == "CropPlanting" &&
                  (x.Action == "Planted" || x.Action == "Loss" || x.Action == "Harvest" || x.Action == "Complete" || x.Action == "Set count")) ||
                                 (x.Module == "Inventory" &&
                                    (x.Action == "Opening stock" || x.Action == "Stock in" || x.Action == "Stock out")) ||
                                 (x.Module == "Livestock" && x.Action == "Stocked")))
            .Select(x => x.OccurredAt)
            .ToListAsync(ct);

        var allDates = cropActivityDates
            .Concat(livestockLogDates)
            .Concat(inventoryUsageDates)
            .Concat(taskDates)
            .Concat(taskHistoryDates)
            .Concat(transactionDates);

        var counts = allDates
            .GroupBy(x => x.Date) // values are already UTC / calendar dates; ToUniversalTime() on an Unspecified value would apply the server's UTC offset and shift the day
            .ToDictionary(g => g.Key, g => g.Count());

        var trend = Enumerable.Range(0, days)
            .Select(i =>
            {
                var date = startDate.AddDays(i);
                return new
                {
                    date = date.ToString("MMM d"),
                    activity = counts.TryGetValue(date, out var count) ? count : 0
                };
            })
            .ToList();

        return Ok(new { days, startDate, endDate, trend });
    }

    [HttpGet("crops")]
    public async Task<IActionResult> GetCrops(CancellationToken ct)
    {
        var u = await CurrentUser(ct); if (u is null) return Unauthorized(); if (!u.FarmId.HasValue) return NoFarm();
        var farmId = u.FarmId.Value;
        return Ok(new {
            varieties = await _db.CropVarieties.AsNoTracking().Where(x=>x.FarmId==farmId).OrderByDescending(x=>x.Id).ToListAsync(ct),
            plantings = await _db.CropPlantings.AsNoTracking().Where(x=>x.FarmId==farmId).OrderByDescending(x=>x.Id).ToListAsync(ct),
            activities = await _db.CropActivities.AsNoTracking().Where(x=>x.FarmId==farmId).OrderByDescending(x=>x.Id).ToListAsync(ct),
            observations = await _db.CropObservations.AsNoTracking().Where(x=>x.FarmId==farmId).OrderByDescending(x=>x.Id).ToListAsync(ct),
            harvests = await _db.HarvestRecords.AsNoTracking().Where(x=>x.FarmId==farmId).OrderByDescending(x=>x.Id).ToListAsync(ct),
            transactions = await _db.FarmOperationTransactions.AsNoTracking().Where(x=>x.FarmId==farmId&&x.Module=="Crop").OrderByDescending(x=>x.OccurredAt).Take(200).ToListAsync(ct)
        });
    }

    [HttpPost("crops/varieties")]
    [Authorize(Policy = Permissions.CropManage)]
    public async Task<IActionResult> AddVariety(CropVarietyDto d, CancellationToken ct)
    { return await AddCrop(d, ct); }
    private async Task<IActionResult> AddCrop(CropVarietyDto d, CancellationToken ct)
    {
        var u=await CurrentUser(ct); if(u is null)return Unauthorized(); if(!u.FarmId.HasValue)return NoFarm();
        if(string.IsNullOrWhiteSpace(d.Crop)||string.IsNullOrWhiteSpace(d.Variety))return BadRequest(new{message="Crop and variety are required."});
        var x=new CropVariety{FarmId=u.FarmId.Value,Crop=d.Crop.Trim(),Variety=d.Variety.Trim(),Notes=d.Notes?.Trim()??""}; _db.CropVarieties.Add(x); await _db.SaveChangesAsync(ct); return Ok(x);
    }
    [HttpDelete("crops/varieties/{id:int}")]
    [Authorize(Policy = Permissions.CropManage)]
    public Task<IActionResult> DeleteVariety(int id,CancellationToken ct)=>DeleteByFarm(_db.CropVarieties,id,ct);

    [HttpPost("crops/plantings")]
    [Authorize(Policy = Permissions.CropManage)]
    public async Task<IActionResult> AddPlanting(CropPlantingDto d,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        if(string.IsNullOrWhiteSpace(d.Crop)||string.IsNullOrWhiteSpace(d.Field))return BadRequest(new{message="Crop and field are required."});
        if(d.InitialCount is <= 0)return BadRequest(new{message="Initial plant count must be greater than 0."});
        if(d.ExpectedHarvest<d.Planted)return BadRequest(new{message="Expected harvest cannot be before the planting date."});
        await using var transaction=await _db.Database.BeginTransactionAsync(ct);
        var x=new CropPlanting{FarmId=u.FarmId.Value,Crop=d.Crop.Trim(),Field=d.Field.Trim(),Planted=d.Planted,ExpectedHarvest=d.ExpectedHarvest,InitialCount=d.InitialCount,CurrentCount=d.InitialCount,LifecycleStatus="Active",Stage=string.IsNullOrWhiteSpace(d.Stage)?"Germination":d.Stage!,Status="ok"};
        _db.CropPlantings.Add(x);await _db.SaveChangesAsync(ct);
        if(d.InitialCount.HasValue)_db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=u.FarmId.Value,Module="Crop",Action="Planted",RelatedRecordType="CropPlanting",RelatedRecordId=x.Id,Quantity=d.InitialCount.Value,Unit="plants",OccurredAt=d.Planted,PerformedBy=u.Name,Notes=$"{x.Crop} in {x.Field}"});
        await _db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Ok(x);
    }

    [HttpDelete("crops/plantings/{id:int}")]
    [Authorize(Policy = Permissions.CropManage)]
    public async Task<IActionResult> DeletePlanting(int id,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        var planting=await _db.CropPlantings.FirstOrDefaultAsync(x=>x.Id==id&&x.FarmId==u.FarmId.Value,ct);
        if(planting is null)return NotFound(new{message="Planting not found."});
        if(planting.LifecycleStatus!="Archived")
        {
            planting.LifecycleStatus="Archived";
            _db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=u.FarmId.Value,Module="Crop",Action="Archived",RelatedRecordType="CropPlanting",RelatedRecordId=planting.Id,Quantity=planting.CurrentCount??0,Unit="plants",OccurredAt=DateTime.UtcNow,Reason="Removed from active planning",PerformedBy=u.Name,Notes=$"{planting.Crop} · {planting.Field}"});
            await _db.SaveChangesAsync(ct);
        }
        return Ok(new{message="Planting archived; its history was retained."});
    }

    [HttpPut("crops/plantings/{id:int}/stage")]
    [Authorize(Policy = Permissions.CropManage)]
    public async Task<IActionResult> UpdatePlantingStage(int id,[FromBody] Dictionary<string,string> d,CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var x=await _db.CropPlantings.FirstOrDefaultAsync(a=>a.Id==id&&a.FarmId==u.FarmId.Value,ct);if(x is null)return NotFound(new{message="Planting not found."});if(d.TryGetValue("stage",out var stage)&&!string.IsNullOrWhiteSpace(stage))x.Stage=stage;if(d.TryGetValue("status",out var status)&&!string.IsNullOrWhiteSpace(status))x.Status=status;await _db.SaveChangesAsync(ct);return Ok(x); }

    [HttpPost("crops/activities")]
    [Authorize(Policy = Permissions.CropRecord)]
    public async Task<IActionResult> AddCropActivity(CropActivityDto d,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        if(string.IsNullOrWhiteSpace(d.Crop))return BadRequest(new{message="Crop is required."});
        var consumesStock=d.InventoryItemId.HasValue;
        if(d.Type is "Fertilization" or "Pesticide" && !consumesStock)return BadRequest(new{message="Select the inventory item used for this treatment."});
        if(consumesStock&&(!d.InventoryQuantity.HasValue||d.InventoryQuantity<=0))return BadRequest(new{message="Consumable quantity must be greater than 0."});
        var eventDate=d.EventDate?.Date??DateTime.UtcNow.Date;
        await using var transaction=consumesStock?await _db.Database.BeginTransactionAsync(ct):null;
        InventoryItem? item=null;
        if(consumesStock)
        {
            item=await _db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(x=>x.Id==d.InventoryItemId&&x.FarmId==u.FarmId.Value,ct);
            if(item is null)return NotFound(new{message="Inventory item not found."});
            var changed=await _db.InventoryItems.Where(x=>x.Id==item.Id&&x.FarmId==u.FarmId.Value&&x.Quantity>=d.InventoryQuantity!.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Quantity,x=>x.Quantity-d.InventoryQuantity!.Value),ct);
            if(changed==0){if(transaction is not null)await transaction.RollbackAsync(ct);return BadRequest(new{message="Not enough inventory available."});}
        }
        if(d.PlantingId.HasValue&&!await _db.CropPlantings.AnyAsync(x=>x.Id==d.PlantingId&&x.FarmId==u.FarmId.Value,ct))return NotFound(new{message="Crop planting not found."});
        if(d.ZoneId.HasValue&&!await _db.Zones.AnyAsync(z=>z.Id==d.ZoneId&&z.FarmId==u.FarmId.Value,ct))return NotFound(new{message="Zone not found."});
        var activity=new CropActivity{FarmId=u.FarmId.Value,Crop=d.Crop.Trim(),EventDate=eventDate,Type=d.Type,Text=d.Text,Who=d.Who};
        _db.CropActivities.Add(activity);
        var activityLedger=new FarmOperationTransaction{FarmId=u.FarmId.Value,ZoneId=d.ZoneId,Module="Crop",Action=consumesStock?$"{d.Type} used":"Crop activity",RelatedRecordType=d.PlantingId.HasValue?"CropPlanting":"Crop",RelatedRecordId=d.PlantingId,InventoryItemId=item?.Id,Quantity=d.InventoryQuantity??0,Unit=item?.Unit??"",OccurredAt=eventDate,Reason=d.Text,PerformedBy=u.Name,Notes=$"Crop: {d.Crop.Trim()}"};
        _db.FarmOperationTransactions.Add(activityLedger);
        if(item is not null)_db.InventoryUsages.Add(new InventoryUsage{FarmId=u.FarmId.Value,ZoneId=d.ZoneId,Item=item.Item,Quantity=d.InventoryQuantity!.Value,Unit=item.Unit,UsedFor=$"{d.Crop.Trim()}: {d.Text}",Who=u.Name,CreatedAt=eventDate});
        await _db.SaveChangesAsync(ct);
        // Link the ledger row to the activity so voiding the activity can reverse the stock deduction.
        activityLedger.SourceType="CropActivity";activityLedger.SourceId=activity.Id;
        await _db.SaveChangesAsync(ct);
        if(transaction is not null)await transaction.CommitAsync(ct);
        return Ok(activity);
    }
    [HttpDelete("crops/activities/{id:int}")]
    [Authorize(Policy = Permissions.CropManage)]
    public Task<IActionResult> DeleteCropActivity(int id,CancellationToken ct)=>DeleteByFarm(_db.CropActivities,id,ct);

    [HttpPost("crops/observations")]
    [Authorize(Policy = Permissions.CropRecord)]
    public async Task<IActionResult> AddCropObservation(CropObservationDto d,CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();if(string.IsNullOrWhiteSpace(d.Crop))return BadRequest(new{message="Crop is required."});var x=new CropObservation{FarmId=u.FarmId.Value,Crop=d.Crop.Trim(),EventDate=d.EventDate?.Date??DateTime.UtcNow.Date,Field=d.Field,Text=d.Text,Severity=d.Severity,Who=d.Who};_db.CropObservations.Add(x);await _db.SaveChangesAsync(ct);return Ok(x); }
    [HttpDelete("crops/observations/{id:int}")]
    [Authorize(Policy = Permissions.CropManage)]
    public Task<IActionResult> DeleteCropObservation(int id,CancellationToken ct)=>DeleteByFarm(_db.CropObservations,id,ct);

    [HttpPost("crops/harvests")]
    [Authorize(Policy = Permissions.CropRecord)]
    public IActionResult AddHarvest(HarvestDto d) => BadRequest(new { message = "Select a planting and record harvested plant count through /api/Operations/crops/plantings/events so crop balances and history stay in sync." });
    [HttpDelete("crops/harvests/{id:int}")]
    [Authorize(Policy = Permissions.CropManage)]
    public Task<IActionResult> DeleteHarvest(int id,CancellationToken ct)=>DeleteByFarm(_db.HarvestRecords,id,ct);

    [HttpGet("livestock")]
    public async Task<IActionResult> GetLivestock(CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var f=u.FarmId.Value;return Ok(new{batches=await _db.LivestockBatches.AsNoTracking().Where(x=>x.FarmId==f).ToListAsync(ct),health=await _db.LivestockHealthRecords.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),vaccinations=await _db.LivestockVaccinations.AsNoTracking().Where(x=>x.FarmId==f).OrderBy(x=>x.Due).ToListAsync(ct),logs=await _db.LivestockLogs.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),production=await _db.LivestockProductions.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),breeding=await _db.LivestockBreedings.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),transactions=await _db.FarmOperationTransactions.AsNoTracking().Where(x=>x.FarmId==f&&x.Module=="Livestock").OrderByDescending(x=>x.OccurredAt).Take(200).ToListAsync(ct)}); }

    [HttpPost("livestock/batches")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> AddLivestock(LivestockBatchDto d,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        if(string.IsNullOrWhiteSpace(d.Name))return BadRequest(new{message="Batch name is required."});
        if(d.InitialCount is <= 0)return BadRequest(new{message="Initial livestock count must be greater than 0."});
        await using var transaction=await _db.Database.BeginTransactionAsync(ct);
        var x=new LivestockBatch{FarmId=u.FarmId.Value,Name=d.Name.Trim(),Size=d.Size,Purpose=d.Purpose,Stage=d.Stage,InitialCount=d.InitialCount,CurrentCount=d.InitialCount,LifecycleStatus="Active",Status="ok"};
        _db.LivestockBatches.Add(x);await _db.SaveChangesAsync(ct);
        if(d.InitialCount.HasValue)_db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=u.FarmId.Value,Module="Livestock",Action="Stocked",RelatedRecordType="LivestockBatch",RelatedRecordId=x.Id,Quantity=d.InitialCount.Value,Unit="animals",OccurredAt=DateTime.UtcNow,PerformedBy=u.Name,Notes=x.Name});
        await _db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Ok(x);
    }
    [HttpPut("livestock/batches/{id:int}/status")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> UpdateLivestockStatus(int id,[FromBody] Dictionary<string,string> d,CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var x=await _db.LivestockBatches.FirstOrDefaultAsync(a=>a.Id==id&&a.FarmId==u.FarmId.Value,ct);if(x is null)return NotFound(new{message="Livestock batch not found."});if(d.TryGetValue("status",out var status)&&!string.IsNullOrWhiteSpace(status))x.Status=status;await _db.SaveChangesAsync(ct);return Ok(x); }

    [HttpDelete("livestock/batches/{id:int}")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> DeleteLivestock(int id,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        var batch=await _db.LivestockBatches.FirstOrDefaultAsync(x=>x.Id==id&&x.FarmId==u.FarmId.Value,ct);
        if(batch is null)return NotFound(new{message="Livestock batch not found."});
        if(batch.LifecycleStatus!="Archived")
        {
            batch.LifecycleStatus="Archived";
            _db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=u.FarmId.Value,Module="Livestock",Action="Archived",RelatedRecordType="LivestockBatch",RelatedRecordId=batch.Id,Quantity=batch.CurrentCount??0,Unit="animals",OccurredAt=DateTime.UtcNow,Reason="Removed from active herd management",PerformedBy=u.Name,Notes=batch.Name});
            await _db.SaveChangesAsync(ct);
        }
        return Ok(new{message="Livestock batch archived; its history was retained."});
    }
    [HttpPost("livestock/health")]
    [Authorize(Policy = Permissions.LivestockRecord)]
    public async Task<IActionResult> AddLivestockHealth(LivestockHealthDto d,CancellationToken ct)=>await AddEntity(d, (u,x)=>new LivestockHealthRecord{FarmId=u.FarmId!.Value,Batch=x.Batch,Text=x.Text,Who=x.Who}, _db.LivestockHealthRecords, ct);
    [HttpDelete("livestock/health/{id:int}")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public Task<IActionResult> DeleteLivestockHealth(int id,CancellationToken ct)=>DeleteByFarm(_db.LivestockHealthRecords,id,ct);
    [HttpPost("livestock/vaccinations")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> AddVaccination(VaccinationDto d,CancellationToken ct)=>await AddEntity(d,(u,x)=>new LivestockVaccination{FarmId=u.FarmId!.Value,Batch=x.Batch,Vaccine=x.Vaccine,Due=x.Due,Status="Scheduled"},_db.LivestockVaccinations,ct);
    [HttpPut("livestock/vaccinations/{id:int}/status")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> UpdateVaccinationStatus(int id,[FromBody] Dictionary<string,string> d,CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var x=await _db.LivestockVaccinations.FirstOrDefaultAsync(a=>a.Id==id&&a.FarmId==u.FarmId.Value,ct);if(x is null)return NotFound(new{message="Vaccination not found."});if(d.TryGetValue("status",out var status)&&!string.IsNullOrWhiteSpace(status))x.Status=status;await _db.SaveChangesAsync(ct);return Ok(x); }

    [HttpDelete("livestock/vaccinations/{id:int}")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public Task<IActionResult> DeleteVaccination(int id,CancellationToken ct)=>DeleteByFarm(_db.LivestockVaccinations,id,ct);
    [HttpPost("livestock/logs")]
    [Authorize(Policy = Permissions.LivestockRecord)]
    public async Task<IActionResult> AddLivestockLog(LivestockLogDto d,CancellationToken ct)
    { if(d.Type.Contains("feed",StringComparison.OrdinalIgnoreCase))return BadRequest(new{message="Record feed through /api/Operations/livestock/feed-usage so inventory is deducted and linked."});return await AddEntity(d,(u,x)=>new LivestockLog{FarmId=u.FarmId!.Value,Type=x.Type,Text=x.Text,Who=x.Who},_db.LivestockLogs,ct); }
    [HttpDelete("livestock/logs/{id:int}")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public Task<IActionResult> DeleteLivestockLog(int id,CancellationToken ct)=>DeleteByFarm(_db.LivestockLogs,id,ct);
    [HttpPost("livestock/production")]
    [Authorize(Policy = Permissions.LivestockRecord)]
    public async Task<IActionResult> AddProduction(LivestockProductionDto d,CancellationToken ct)=>await AddEntity(d,(u,x)=>new LivestockProduction{FarmId=u.FarmId!.Value,Batch=x.Batch,Metric=x.Metric,Value=x.Value,Date=x.Date},_db.LivestockProductions,ct);
    [HttpDelete("livestock/production/{id:int}")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public Task<IActionResult> DeleteProduction(int id,CancellationToken ct)=>DeleteByFarm(_db.LivestockProductions,id,ct);
    [HttpPost("livestock/breeding")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public async Task<IActionResult> AddBreeding(LivestockBreedingDto d,CancellationToken ct)=>await AddEntity(d,(u,x)=>new LivestockBreeding{FarmId=u.FarmId!.Value,Batch=x.Batch,Event=x.Event,Date=x.Date,Notes=x.Notes??""},_db.LivestockBreedings,ct);
    [HttpDelete("livestock/breeding/{id:int}")]
    [Authorize(Policy = Permissions.LivestockManage)]
    public Task<IActionResult> DeleteBreeding(int id,CancellationToken ct)=>DeleteByFarm(_db.LivestockBreedings,id,ct);

    [HttpGet("inventory")]
    public async Task<IActionResult> GetInventory(CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var f=u.FarmId.Value;return Ok(new{items=await _db.InventoryItems.AsNoTracking().Where(x=>x.FarmId==f).ToListAsync(ct),usage=await _db.InventoryUsages.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),suppliers=await _db.Suppliers.AsNoTracking().Where(x=>x.FarmId==f).ToListAsync(ct),purchases=await _db.PurchaseLogs.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),costs=await _db.OperatingCosts.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).ToListAsync(ct),transactions=await _db.FarmOperationTransactions.AsNoTracking().Where(x=>x.FarmId==f&&(x.Module=="Inventory"||x.InventoryItemId!=null)).OrderByDescending(x=>x.OccurredAt).Take(200).ToListAsync(ct)}); }
    [HttpPost("inventory/items")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> AddInventory(InventoryItemDto d,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        if(string.IsNullOrWhiteSpace(d.Item)||string.IsNullOrWhiteSpace(d.Unit))return BadRequest(new{message="Item name and unit are required."});
        if(d.Quantity<0)return BadRequest(new{message="Opening stock cannot be negative."});
        if(d.Reorder<0)return BadRequest(new{message="Reorder level cannot be negative."});
        await using var transaction=await _db.Database.BeginTransactionAsync(ct);
        var item=new InventoryItem{FarmId=u.FarmId.Value,Item=d.Item.Trim(),Category=d.Category,Quantity=d.Quantity,Unit=d.Unit.Trim(),Reorder=d.Reorder};
        _db.InventoryItems.Add(item);await _db.SaveChangesAsync(ct);
        if(d.Quantity>0)_db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=u.FarmId.Value,Module="Inventory",Action="Opening stock",RelatedRecordType="InventoryItem",RelatedRecordId=item.Id,InventoryItemId=item.Id,Quantity=d.Quantity,Unit=item.Unit,OccurredAt=DateTime.UtcNow,PerformedBy=u.Name,Notes="Initial inventory balance"});
        await _db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Ok(item);
    }
    [HttpPut("inventory/items/{id:int}/quantity")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> AdjustInventoryQuantity(int id, [FromBody] Dictionary<string,decimal> d, CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        var farmId=u.FarmId.Value;
        if(d is null||!d.TryGetValue("delta",out var delta)||delta==0)return BadRequest(new{message="A nonzero quantity change is required."});
        var x=await _db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(a=>a.Id==id&&a.FarmId==farmId,ct);
        if(x is null)return NotFound(new{message="Inventory item not found."});
        await using var transaction=await _db.Database.BeginTransactionAsync(ct);
        // Guarded, atomic update: a read-modify-write here could lose a concurrent change or let stock go negative.
        var changed=await _db.InventoryItems.Where(a=>a.Id==id&&a.FarmId==farmId&&a.Quantity+delta>=0).ExecuteUpdateAsync(setters=>setters.SetProperty(a=>a.Quantity,a=>a.Quantity+delta),ct);
        if(changed==0){await transaction.RollbackAsync(ct);return BadRequest(new{message="Not enough stock available."});}
        _db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=farmId,Module="Inventory",Action=delta>0?"Stock in":"Stock out",RelatedRecordType="InventoryItem",RelatedRecordId=x.Id,InventoryItemId=x.Id,Quantity=Math.Abs(delta),Unit=x.Unit,OccurredAt=DateTime.UtcNow,Reason="Manual quantity adjustment",PerformedBy=u.Name});
        await _db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
        return Ok(await _db.InventoryItems.AsNoTracking().FirstAsync(a=>a.Id==id,ct));
    }

    [HttpDelete("inventory/items/{id:int}")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public IActionResult DeleteInventory(int id) => Conflict(new { message = "Inventory history is retained. Record a stock-out instead of deleting the item." });
    [HttpPost("inventory/usage")]
    [Authorize(Policy = Permissions.InventoryUse)]
    public async Task<IActionResult> UseInventory(InventoryUsageDto d,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        if(d.Quantity<=0)return BadRequest(new{message="Usage quantity must be greater than 0."});
        var item=await _db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(x=>x.FarmId==u.FarmId.Value&&(d.InventoryItemId.HasValue?x.Id==d.InventoryItemId.Value:x.Item==d.Item),ct);
        if(item is null)return NotFound(new{message="Inventory item not found."});
        if(d.RelatedModule=="Livestock"&&(!d.RelatedRecordId.HasValue||!await _db.LivestockBatches.AnyAsync(x=>x.Id==d.RelatedRecordId&&x.FarmId==u.FarmId.Value,ct)))return NotFound(new{message="Livestock batch not found."});
        if(d.RelatedModule=="Crop"&&(!d.RelatedRecordId.HasValue||!await _db.CropPlantings.AnyAsync(x=>x.Id==d.RelatedRecordId&&x.FarmId==u.FarmId.Value,ct)))return NotFound(new{message="Crop planting not found."});
        if(d.ZoneId.HasValue&&!await _db.Zones.AnyAsync(z=>z.Id==d.ZoneId&&z.FarmId==u.FarmId.Value,ct))return NotFound(new{message="Zone not found."});
        var eventDate=d.Date??DateTime.UtcNow;
        await using var transaction=await _db.Database.BeginTransactionAsync(ct);
        var changed=await _db.InventoryItems.Where(x=>x.Id==item.Id&&x.FarmId==u.FarmId.Value&&x.Quantity>=d.Quantity).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Quantity,x=>x.Quantity-d.Quantity),ct);
        if(changed==0){await transaction.RollbackAsync(ct);return BadRequest(new{message="Not enough stock available."});}
        var usage=new InventoryUsage{FarmId=u.FarmId.Value,ZoneId=d.ZoneId,Item=item.Item,Quantity=d.Quantity,Unit=item.Unit,UsedFor=d.UsedFor,Who=u.Name,CreatedAt=eventDate};
        _db.InventoryUsages.Add(usage);
        var module=d.RelatedModule is "Crop" or "Livestock"?d.RelatedModule:"Inventory";
        _db.FarmOperationTransactions.Add(new FarmOperationTransaction{FarmId=u.FarmId.Value,ZoneId=d.ZoneId,Module=module,Action="Consumable used",RelatedRecordType=d.RelatedModule,RelatedRecordId=d.RelatedRecordId,InventoryItemId=item.Id,Quantity=d.Quantity,Unit=item.Unit,OccurredAt=eventDate,Reason=d.UsedFor,PerformedBy=u.Name,Notes=item.Item});
        await _db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Ok(usage);
    }
    /// <summary>Pending (request) -> Placed (order) -> Received, or Cancelled. Received and Cancelled are final.</summary>
    [HttpPut("inventory/purchases/{id:int}/status")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> UpdatePurchaseStatus(int id,[FromBody]Dictionary<string,string> d,CancellationToken ct)
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        var farmId=u.FarmId.Value;
        if(d is null||!d.TryGetValue("status",out var target)||target is not("Placed" or "Cancelled"))
            return BadRequest(new{message="Choose Placed or Cancelled."});
        var purchase=await _db.PurchaseLogs.AsNoTracking().FirstOrDefaultAsync(x=>x.Id==id&&x.FarmId==farmId,ct);
        if(purchase is null)return NotFound(new{message="Purchase not found."});
        var allowedFrom=target=="Placed"?new[]{"Pending"}:new[]{"Pending","Placed"};
        if(!allowedFrom.Contains(purchase.Status))
            return Conflict(new{message=$"A {purchase.Status.ToLowerInvariant()} purchase cannot be marked {target.ToLowerInvariant()}."});
        // Guarded update: only moves the status if nobody changed it since it was read.
        var changed=await _db.PurchaseLogs.Where(x=>x.Id==id&&x.FarmId==farmId&&x.Status==purchase.Status)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,target),ct);
        if(changed==0)return Conflict(new{message="This purchase was changed by someone else. Refresh and try again."});
        return Ok(await _db.PurchaseLogs.AsNoTracking().FirstAsync(x=>x.Id==id,ct));
    }

    [HttpPost("inventory/suppliers")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> AddSupplier(SupplierDto d,CancellationToken ct)=>await AddEntity(d,(u,x)=>new Supplier{FarmId=u.FarmId!.Value,Name=x.Name,Contact=x.Contact,Category=x.Category},_db.Suppliers,ct);
    [HttpDelete("inventory/suppliers/{id:int}")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public Task<IActionResult> DeleteSupplier(int id,CancellationToken ct)=>DeleteByFarm(_db.Suppliers,id,ct);
    [HttpPost("inventory/purchases")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> AddPurchase(PurchaseLogDto d,CancellationToken ct)=>await AddEntity(d,(u,x)=>new PurchaseLog{FarmId=u.FarmId!.Value,Type=x.Type,Text=x.Text,Who=x.Who,Status=x.Type=="Request"?"Pending":"Placed"},_db.PurchaseLogs,ct);
    [HttpDelete("inventory/purchases/{id:int}")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public IActionResult DeletePurchase(int id) => Conflict(new { message = "Purchase history is retained. Update the purchase status instead of deleting it." });

    [HttpPost("inventory/purchases/{id:int}/receive")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> ReceivePurchase(int id, PurchaseReceiveDto request, CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        if (request.Quantity <= 0) return BadRequest(new { message = "Received quantity must be greater than 0." });
        if (request.PurchaseId != id) return BadRequest(new { message = "Purchase ID in the route and request must match." });
        var purchase = await _db.PurchaseLogs.FirstOrDefaultAsync(x => x.Id == id && x.FarmId == user.FarmId, ct);
        if (purchase is null) return NotFound(new { message = "Purchase not found." });
        if (purchase.Status == "Received") return Conflict(new { message = "This purchase has already been received." });
        if (purchase.Status == "Cancelled") return Conflict(new { message = "This purchase was cancelled and cannot be received." });
        if (purchase.Status == "Pending") return Conflict(new { message = "Mark this request as placed before receiving it." });
        var item = await _db.InventoryItems.FirstOrDefaultAsync(x => x.Id == request.InventoryItemId && x.FarmId == user.FarmId, ct);
        if (item is null) return NotFound(new { message = "Inventory item not found." });
        await using var transactionScope = await _db.Database.BeginTransactionAsync(ct);

        // Claim the purchase atomically first. With the previous read-modify-write,
        // two simultaneous requests could both pass the Status check above and add
        // the stock twice (or lose one of the updates).
        var claimed = await _db.PurchaseLogs
            .Where(x => x.Id == id && x.FarmId == user.FarmId && x.Status == "Placed")
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, "Received"), ct);
        if (claimed == 0)
        {
            await transactionScope.RollbackAsync(ct);
            return Conflict(new { message = "This purchase has already been received." });
        }

        await _db.InventoryItems
            .Where(x => x.Id == item.Id && x.FarmId == user.FarmId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Quantity, x => x.Quantity + request.Quantity), ct);
        await _db.Entry(item).ReloadAsync(ct);
        await _db.Entry(purchase).ReloadAsync(ct);

        _db.FarmOperationTransactions.Add(new FarmOperationTransaction
        {
            FarmId = user.FarmId.Value, Module = "Inventory", Action = "Stock in",
            RelatedRecordType = "PurchaseLog", RelatedRecordId = purchase.Id,
            InventoryItemId = item.Id, Quantity = request.Quantity, Unit = item.Unit,
            SourceType = "PurchaseLog", SourceId = purchase.Id,
            OccurredAt = request.Date, Reason = "Purchase received", PerformedBy = user.Name,
            Notes = request.Notes ?? purchase.Text
        });
        await _db.SaveChangesAsync(ct);
        await transactionScope.CommitAsync(ct);
        return Ok(new { purchase, item });
    }

    [HttpGet("inventory/summary")]
    public async Task<IActionResult> GetInventorySummary(CancellationToken ct)
    {
        var user = await CurrentUser(ct);
        if (user?.FarmId is null) return NoFarm();
        var farmId = user.FarmId.Value;
        var items = await _db.InventoryItems.AsNoTracking().Where(x => x.FarmId == farmId).ToListAsync(ct);
        var transactions = await _db.FarmOperationTransactions.AsNoTracking()
            .Where(x => x.FarmId == farmId && x.InventoryItemId != null).ToListAsync(ct);
        var summary = items.Select(item =>
        {
            // Net view: a reversed entry and its reversal row cancel each other out, so a
            // correction never inflates additions, deductions or losses.
            var rows = transactions.Where(x => x.InventoryItemId == item.Id && !x.IsReversed && x.Action != LedgerReversal.ReversalAction).ToList();
            var starting = rows.Where(x => x.Action == "Opening stock").Sum(x => x.Quantity);
            var additions = rows.Where(x => x.Action == "Stock in").Sum(x => x.Quantity);
            var losses = rows.Where(x => x.Action == "Waste").Sum(x => x.Quantity);
            var deductions = rows.Where(x => x.Action != "Opening stock" && x.Action != "Stock in" && x.Action != "Waste").Sum(x => x.Quantity);
            var reversals = transactions.Count(x => x.InventoryItemId == item.Id && x.Action == LedgerReversal.ReversalAction);
            var calculated = starting + additions - deductions - losses;
            return new { itemId = item.Id, item = item.Item, category = item.Category, unit = item.Unit,
                startingQuantity = starting, additions, deductions, losses, reversals, currentQuantity = item.Quantity,
                calculatedQuantity = calculated,
                variance = item.Quantity - calculated, reorderLevel = item.Reorder,
                needsReorder = item.Quantity <= item.Reorder };
        }).ToList();
        return Ok(new { summary });
    }

    [HttpPost("inventory/costs")]
    [Authorize(Policy = Permissions.InventoryManage)]
    public async Task<IActionResult> AddCost(OperatingCostDto d,CancellationToken ct)=>await AddEntity(d,(u,x)=>new OperatingCost{FarmId=u.FarmId!.Value,Date=x.Date,Category=x.Category,Description=x.Description,Amount=x.Amount},_db.OperatingCosts,ct);

    [HttpGet("tasks")]
    public async Task<IActionResult> GetTasks(CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var f=u.FarmId.Value;return Ok(new{tasks=await _db.FarmTasks.AsNoTracking().Where(x=>x.FarmId==f).OrderBy(x=>x.Deadline).ToListAsync(ct),history=await _db.TaskHistories.AsNoTracking().Where(x=>x.FarmId==f).OrderByDescending(x=>x.Id).Take(100).ToListAsync(ct)}); }
    [HttpPost("tasks")]
    [Authorize(Policy = Permissions.TasksManage)]
    public async Task<IActionResult> AddTask(FarmTaskDto d,CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();if(string.IsNullOrWhiteSpace(d.Title))return BadRequest(new{message="Task title is required."});var x=new FarmTask{FarmId=u.FarmId.Value,Title=d.Title.Trim(),Link=d.Link??"",Assignee=d.Assignee,Priority=d.Priority,Deadline=d.Deadline,Status="Pending"};_db.FarmTasks.Add(x);await _db.SaveChangesAsync(ct);_db.TaskHistories.Add(new TaskHistory{FarmId=u.FarmId.Value,FarmTaskId=x.Id,Action="Task created",Status=x.Status,ChangedBy=u.Name});await _db.SaveChangesAsync(ct);return Ok(x); }
    [HttpPut("tasks/{id:int}/status")]
    [Authorize(Policy = Permissions.TasksUpdateStatus)]
    public async Task<IActionResult> UpdateTaskStatus(int id,TaskStatusDto d,[FromServices] IAuthorizationService authorization,CancellationToken ct)
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var x=await _db.FarmTasks.FirstOrDefaultAsync(a=>a.Id==id&&a.FarmId==u.FarmId.Value,ct);if(x is null)return NotFound(new{message="Task not found."});
      // Without tasks.manage a person may only update tasks assigned to them (matched on name or email).
      if(!(await authorization.AuthorizeAsync(User,Permissions.TasksManage)).Succeeded){var who=(x.Assignee??"").Trim();if(who.Length==0||!(string.Equals(who,u.Name,StringComparison.OrdinalIgnoreCase)||string.Equals(who,u.Email,StringComparison.OrdinalIgnoreCase)))return StatusCode(403,new{message="You can only update tasks assigned to you."});}var allowed=new[]{"Pending","In Progress","Completed","Cancelled"};if(!allowed.Contains(d.Status))return BadRequest(new{message="Invalid task status."});x.Status=d.Status;x.CompletedAt=d.Status=="Completed"?DateTime.UtcNow:null;_db.TaskHistories.Add(new TaskHistory{FarmId=u.FarmId.Value,FarmTaskId=x.Id,Action=$"Status changed to {x.Status}",Status=x.Status,ChangedBy=u.Name});await _db.SaveChangesAsync(ct);return Ok(x); }
    [HttpDelete("tasks/{id:int}")]
    [Authorize(Policy = Permissions.TasksManage)]
    public Task<IActionResult> DeleteTask(int id,CancellationToken ct)=>DeleteByFarm(_db.FarmTasks,id,ct);

    // ---------- Fields and assets (saved on the server, never deleted - only voided) ----------
    private static readonly string[] FieldStatuses = { "ok", "watch", "alert" };
    private static readonly string[] AssetStatuses = { "Operational", "Maintenance", "Out of service" };
    private static string Clean(string? value) => (value ?? "").Trim();

    [HttpGet("fields-assets")]
    public async Task<IActionResult> GetFieldsAndAssets(CancellationToken ct)
    {
        var u = await CurrentUser(ct);
        if (u is null) return Unauthorized();
        if (!u.FarmId.HasValue) return NoFarm();
        var f = u.FarmId.Value;
        var fields = await _db.FarmFields.AsNoTracking().Where(x => x.FarmId == f).OrderBy(x => x.Name).ToListAsync(ct);
        var assets = await _db.FarmAssets.AsNoTracking().Where(x => x.FarmId == f).OrderBy(x => x.Name).ToListAsync(ct);
        return Ok(new { fields, assets });
    }

    [HttpPost("fields")]
    [Authorize(Policy = Permissions.FieldsManage)]
    public async Task<IActionResult> AddField(FarmFieldDto d, CancellationToken ct)
    {
        var u = await CurrentUser(ct);
        if (u is null) return Unauthorized();
        if (!u.FarmId.HasValue) return NoFarm();
        var name = Clean(d.Name); var size = Clean(d.Size); var crop = Clean(d.Crop); var stage = Clean(d.Stage);
        if (name.Length == 0) return BadRequest(new { message = "Field name is required." });
        if (name.Length > 200 || size.Length > 100 || crop.Length > 200 || stage.Length > 100)
            return BadRequest(new { message = "One of the values is too long." });
        var x = new FarmField { FarmId = u.FarmId.Value, Name = name, Size = size, Crop = crop, Stage = stage, Status = "ok" };
        _db.FarmFields.Add(x);
        await _db.SaveChangesAsync(ct);
        return Ok(x);
    }

    [HttpPut("fields/{id:int}/status")]
    [Authorize(Policy = Permissions.FieldsManage)]
    public async Task<IActionResult> UpdateFieldStatus(int id, TaskStatusDto d, CancellationToken ct)
    {
        var u = await CurrentUser(ct);
        if (u is null) return Unauthorized();
        if (!u.FarmId.HasValue) return NoFarm();
        if (!FieldStatuses.Contains(d.Status)) return BadRequest(new { message = "Invalid field status." });
        var x = await _db.FarmFields.FirstOrDefaultAsync(a => a.Id == id && a.FarmId == u.FarmId.Value, ct);
        if (x is null) return NotFound(new { message = "Field not found." });
        x.Status = d.Status;
        await _db.SaveChangesAsync(ct);
        return Ok(x);
    }

    [HttpDelete("fields/{id:int}")]
    [Authorize(Policy = Permissions.FieldsManage)]
    public Task<IActionResult> DeleteField(int id, CancellationToken ct) => DeleteByFarm(_db.FarmFields, id, ct);

    [HttpPost("assets")]
    [Authorize(Policy = Permissions.AssetsManage)]
    public async Task<IActionResult> AddAsset(FarmAssetDto d, CancellationToken ct)
    {
        var u = await CurrentUser(ct);
        if (u is null) return Unauthorized();
        if (!u.FarmId.HasValue) return NoFarm();
        var name = Clean(d.Name); var type = Clean(d.Type); var location = Clean(d.Location);
        if (name.Length == 0) return BadRequest(new { message = "Asset name is required." });
        if (name.Length > 200 || type.Length > 100 || location.Length > 200)
            return BadRequest(new { message = "One of the values is too long." });
        var x = new FarmAsset { FarmId = u.FarmId.Value, Name = name, Type = type, Location = location, Status = "Operational" };
        _db.FarmAssets.Add(x);
        await _db.SaveChangesAsync(ct);
        return Ok(x);
    }

    [HttpPut("assets/{id:int}/status")]
    [Authorize(Policy = Permissions.AssetsManage)]
    public async Task<IActionResult> UpdateAssetStatus(int id, TaskStatusDto d, CancellationToken ct)
    {
        var u = await CurrentUser(ct);
        if (u is null) return Unauthorized();
        if (!u.FarmId.HasValue) return NoFarm();
        if (!AssetStatuses.Contains(d.Status)) return BadRequest(new { message = "Invalid asset status." });
        var x = await _db.FarmAssets.FirstOrDefaultAsync(a => a.Id == id && a.FarmId == u.FarmId.Value, ct);
        if (x is null) return NotFound(new { message = "Asset not found." });
        x.Status = d.Status;
        await _db.SaveChangesAsync(ct);
        return Ok(x);
    }

    [HttpDelete("assets/{id:int}")]
    [Authorize(Policy = Permissions.AssetsManage)]
    public Task<IActionResult> DeleteAsset(int id, CancellationToken ct) => DeleteByFarm(_db.FarmAssets, id, ct);

    private async Task<IActionResult> AddEntity<TDto,TEntity>(TDto dto,Func<User,TDto,TEntity> factory,DbSet<TEntity> set,CancellationToken ct) where TEntity:class
    { var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();var entity=factory(u,dto);set.Add(entity);await _db.SaveChangesAsync(ct);return Ok(entity); }

    /// <summary>
    /// "Delete" never removes a row. The record is voided (who / when / why), hidden from
    /// normal reads, and - for records that changed a quantity - the ledger effect is reversed.
    /// An optional ?reason= can be supplied; otherwise "Removed by user" is recorded.
    /// </summary>
    private async Task<IActionResult> DeleteByFarm<TEntity>(DbSet<TEntity> set,int id,CancellationToken ct) where TEntity:class,IVoidable
    {
        var u=await CurrentUser(ct);if(u is null)return Unauthorized();if(!u.FarmId.HasValue)return NoFarm();
        var farmId=u.FarmId.Value;
        var entity=await set.IgnoreQueryFilters().FirstOrDefaultAsync(e=>EF.Property<int>(e,"Id")==id&&EF.Property<int>(e,"FarmId")==farmId,ct);
        if(entity is null||entity.IsVoided)return NotFound(new{message="Record not found."});

        var reason=Request.Query.TryGetValue("reason",out var supplied)&&!string.IsNullOrWhiteSpace(supplied)?supplied.ToString().Trim():"Removed by user";
        if(reason.Length>500)reason=reason[..500];

        var sourceType=typeof(TEntity).Name switch{"CropActivity"=>"CropActivity","LivestockLog"=>"LivestockLog","HarvestRecord"=>"HarvestRecord",_=>null};
        await using var scope=await _db.Database.BeginTransactionAsync(ct);
        if(sourceType is not null)
        {
            var error=await LedgerReversal.ReverseForSourceAsync(_db,u,sourceType,id,reason,ct);
            if(error is not null){await scope.RollbackAsync(ct);return Conflict(new{message=error});}
        }
        LedgerReversal.MarkVoided(entity,u,reason);
        await _db.SaveChangesAsync(ct);await scope.CommitAsync(ct);
        return Ok(new{message="Record removed from the active lists. The original entry is kept for auditing.",voided=true});
    }
}
