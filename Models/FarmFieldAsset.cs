namespace FarmManagement.API.Models;

/// <summary>A field or plot on the farm. Never deleted - removing it voids it (see IVoidable).</summary>
public class FarmField : IVoidable
{
    public int Id { get; set; }
    public int FarmId { get; set; }
    public Farm? Farm { get; set; }
    public string Name { get; set; } = "";
    public string Size { get; set; } = "";
    public string Crop { get; set; } = "";
    public string Stage { get; set; } = "";
    /// <summary>ok, watch or alert.</summary>
    public string Status { get; set; } = "ok";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
}

/// <summary>A farm asset such as a tractor or pump. Never deleted - removing it voids it.</summary>
public class FarmAsset : IVoidable
{
    public int Id { get; set; }
    public int FarmId { get; set; }
    public Farm? Farm { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string Location { get; set; } = "";
    /// <summary>Operational, Maintenance or Out of service.</summary>
    public string Status { get; set; } = "Operational";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
}
