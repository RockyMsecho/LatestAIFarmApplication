namespace FarmManagement.API.Models;
public class Supplier : IVoidable { public int Id { get; set; } public int FarmId { get; set; } public Farm? Farm { get; set; } public string Name { get; set; } = ""; public string Contact { get; set; } = ""; public string Category { get; set; } = ""; 

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
}
