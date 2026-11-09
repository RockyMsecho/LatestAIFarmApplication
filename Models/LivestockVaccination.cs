namespace FarmManagement.API.Models;
public class LivestockVaccination : IVoidable { public int Id { get; set; } public int FarmId { get; set; } public Farm? Farm { get; set; } public string Batch { get; set; } = ""; public string Vaccine { get; set; } = ""; public DateTime Due { get; set; } public string Status { get; set; } = "Scheduled"; 

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
}
