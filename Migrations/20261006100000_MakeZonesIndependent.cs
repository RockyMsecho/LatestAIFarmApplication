using FarmManagement.API.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FarmManagement.API.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261006100000_MakeZonesIndependent")]
    public partial class MakeZonesIndependent : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every step is guarded so the migration can be applied to a database
            // where some or all of it was already done by hand.
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Zones', N'FarmId') IS NULL
    ALTER TABLE [Zones] ADD [FarmId] int NULL;");

            // Back-fill from the parent greenhouse (table is [Greenhouse], singular).
            migrationBuilder.Sql(@"
UPDATE z
SET FarmId = g.FarmId
FROM [Zones] z
INNER JOIN [Greenhouse] g ON z.GreenhouseId = g.Id
WHERE z.FarmId IS NULL;");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID(N'[Zones]') AND name = N'FarmId' AND is_nullable = 1)
   AND NOT EXISTS (SELECT 1 FROM [Zones] WHERE FarmId IS NULL)
    ALTER TABLE [Zones] ALTER COLUMN [FarmId] int NOT NULL;");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID(N'[Zones]') AND name = N'GreenhouseId' AND is_nullable = 0)
    ALTER TABLE [Zones] ALTER COLUMN [GreenhouseId] int NULL;");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Zones_FarmId' AND object_id = OBJECT_ID(N'[Zones]'))
    CREATE INDEX [IX_Zones_FarmId] ON [Zones] ([FarmId]);");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Zones_Farms_FarmId')
    ALTER TABLE [Zones] ADD CONSTRAINT [FK_Zones_Farms_FarmId]
        FOREIGN KEY ([FarmId]) REFERENCES [Farms] ([Id]) ON DELETE NO ACTION;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Zones_Farms_FarmId",
                table: "Zones");

            migrationBuilder.DropIndex(
                name: "IX_Zones_FarmId",
                table: "Zones");

            migrationBuilder.AlterColumn<int>(
                name: "GreenhouseId",
                table: "Zones",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "FarmId",
                table: "Zones");
        }
    }
}
