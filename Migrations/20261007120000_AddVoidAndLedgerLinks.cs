using FarmManagement.API.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FarmManagement.API.Migrations
{
    /// <summary>
    /// Void-instead-of-delete (audit trail), ledger links + reversals, zone on stock movements,
    /// and the stored harvested-plant count. Every step is guarded so it is safe to run on a
    /// database where some columns were already added by hand.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261007120000_AddVoidAndLedgerLinks")]
    public partial class AddVoidAndLedgerLinks : Migration
    {
        private static readonly string[] VoidableTables =
        {
            "CropActivities", "CropObservations", "CropVarieties", "HarvestRecords",
            "LivestockLogs", "LivestockHealthRecords", "LivestockVaccinations",
            "LivestockBreedings", "LivestockProductions", "FarmTasks", "Suppliers"
        };

        private static void AddColumnIfMissing(MigrationBuilder mb, string table, string column, string definition) =>
            mb.Sql($"IF COL_LENGTH(N'{table}', N'{column}') IS NULL ALTER TABLE [{table}] ADD [{column}] {definition};");

        private static void DropColumnIfPresent(MigrationBuilder mb, string table, string column) =>
            mb.Sql($@"
IF COL_LENGTH(N'{table}', N'{column}') IS NOT NULL
BEGIN
    DECLARE @df nvarchar(256) = (
        SELECT dc.name FROM sys.default_constraints dc
        JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
        WHERE dc.parent_object_id = OBJECT_ID(N'[{table}]') AND c.name = N'{column}');
    IF @df IS NOT NULL EXEC(N'ALTER TABLE [{table}] DROP CONSTRAINT [' + @df + N']');
    ALTER TABLE [{table}] DROP COLUMN [{column}];
END");

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in VoidableTables)
            {
                AddColumnIfMissing(migrationBuilder, table, "IsVoided", $"bit NOT NULL CONSTRAINT [DF_{table}_IsVoided] DEFAULT 0");
                AddColumnIfMissing(migrationBuilder, table, "VoidedAt", "datetime2 NULL");
                AddColumnIfMissing(migrationBuilder, table, "VoidedBy", "nvarchar(max) NULL");
                AddColumnIfMissing(migrationBuilder, table, "VoidReason", "nvarchar(max) NULL");
            }

            AddColumnIfMissing(migrationBuilder, "FarmOperationTransactions", "ZoneId", "int NULL");
            AddColumnIfMissing(migrationBuilder, "FarmOperationTransactions", "SourceType", "nvarchar(max) NULL");
            AddColumnIfMissing(migrationBuilder, "FarmOperationTransactions", "SourceId", "int NULL");
            AddColumnIfMissing(migrationBuilder, "FarmOperationTransactions", "ReversesTransactionId", "int NULL");
            AddColumnIfMissing(migrationBuilder, "FarmOperationTransactions", "IsReversed",
                "bit NOT NULL CONSTRAINT [DF_FarmOperationTransactions_IsReversed] DEFAULT 0");
            AddColumnIfMissing(migrationBuilder, "InventoryUsages", "ZoneId", "int NULL");
            AddColumnIfMissing(migrationBuilder, "CropPlantings", "HarvestedCount",
                "int NOT NULL CONSTRAINT [DF_CropPlantings_HarvestedCount] DEFAULT 0");

            // Back-fill the harvested count from harvest events already in the ledger.
            migrationBuilder.Sql(@"
UPDATE p
SET HarvestedCount = ISNULL(h.Total, 0)
FROM [CropPlantings] p
OUTER APPLY (
    SELECT CAST(SUM(t.Quantity) AS int) AS Total
    FROM [FarmOperationTransactions] t
    WHERE t.Module = N'Crop' AND t.Action = N'Harvest'
      AND t.RelatedRecordType = N'CropPlanting' AND t.RelatedRecordId = p.Id
) h
WHERE p.HarvestedCount = 0;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            DropColumnIfPresent(migrationBuilder, "CropPlantings", "HarvestedCount");
            DropColumnIfPresent(migrationBuilder, "InventoryUsages", "ZoneId");
            foreach (var column in new[] { "IsReversed", "ReversesTransactionId", "SourceId", "SourceType", "ZoneId" })
                DropColumnIfPresent(migrationBuilder, "FarmOperationTransactions", column);

            foreach (var table in VoidableTables)
                foreach (var column in new[] { "VoidReason", "VoidedBy", "VoidedAt", "IsVoided" })
                    DropColumnIfPresent(migrationBuilder, table, column);
        }
    }
}
