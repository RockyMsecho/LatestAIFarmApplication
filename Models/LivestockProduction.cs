namespace FarmManagement.API.Models;
public class LivestockProduction : IVoidable { public int Id { get; set; } public int FarmId { get; set; } public Farm? Farm { get; set; } public string Batch { get; set; } = ""; public string Metric { get; set; } = ""; public string Value { get; set; } = ""; public DateTime Date { get; set; } 

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
}
