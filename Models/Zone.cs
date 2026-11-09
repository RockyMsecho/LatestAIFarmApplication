namespace FarmManagement.API.Models
{
    public class Zone
    {
        public int Id { get; set; }

        public string ZoneName { get; set; } = string.Empty;

        public string ZoneType { get; set; } = string.Empty;

        public decimal Area { get; set; }

        public string AreaUnit { get; set; } = "m²";

        public string Status { get; set; } = "active";

        public int FarmId { get; set; }

        public Farm? Farm { get; set; }

        public int? GreenhouseId { get; set; }

        public Greenhouse? Greenhouse { get; set; }
    }
}
