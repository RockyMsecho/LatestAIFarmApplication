namespace FarmManagement.API.Models;
public class HarvestRecord : IVoidable { public int Id { get; set; } public int FarmId { get; set; } public Farm? Farm { get; set; } public string Crop { get; set; } = ""; public string Field { get; set; } = ""; public DateTime Date { get; set; } public decimal Quantity { get; set; } public string Unit { get; set; } = "kg"; 

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
}
