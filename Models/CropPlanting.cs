namespace FarmManagement.API.Models;

public class CropPlanting
{
	public int Id { get; set; }
	public int FarmId { get; set; }
	public Farm? Farm { get; set; }
	public string Crop { get; set; } = "";
	public string Field { get; set; } = "";
	public DateTime Planted { get; set; }
	public DateTime ExpectedHarvest { get; set; }
	public int? InitialCount { get; set; }
	public int? CurrentCount { get; set; }
	public string LifecycleStatus { get; set; } = "Active";
	public string Stage { get; set; } = "Germination";
	public string Status { get; set; } = "ok";

    /// <summary>Total plants harvested so far (kept in step with Harvest / reversed Harvest events).</summary>
    public int HarvestedCount { get; set; }

    /// <summary>Derived, not stored: Not harvested / Partially harvested / Fully harvested / Lost / Completed (no harvest).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string HarvestStatus => LifecycleStatus switch
    {
        "Depleted" => HarvestedCount > 0 ? "Partially harvested (rest lost)" : "Lost",
        "Completed" => HarvestedCount > 0 ? "Fully harvested" : "Completed (no harvest)",
        "Archived" => "Archived",
        _ => HarvestedCount > 0 ? "Partially harvested" : "Not harvested"
    };
}
