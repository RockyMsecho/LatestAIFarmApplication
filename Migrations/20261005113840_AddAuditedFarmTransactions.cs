using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FarmManagement.API.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditedFarmTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CurrentCount",
                table: "LivestockBatches",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InitialCount",
                table: "LivestockBatches",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LifecycleStatus",
                table: "LivestockBatches",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.AddColumn<int>(
                name: "CurrentCount",
                table: "CropPlantings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InitialCount",
                table: "CropPlantings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LifecycleStatus",
                table: "CropPlantings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.CreateTable(
                name: "FarmOperationTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FarmId = table.Column<int>(type: "int", nullable: false),
                    Module = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RelatedRecordType = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    RelatedRecordId = table.Column<int>(type: "int", nullable: true),
                    InventoryItemId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Destination = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PerformedBy = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FarmOperationTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FarmOperationTransactions_Farms_FarmId",
                        column: x => x.FarmId,
                        principalTable: "Farms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FarmOperationTransactions_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FarmOperationTransactions_FarmId_OccurredAt",
                table: "FarmOperationTransactions",
                columns: new[] { "FarmId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FarmOperationTransactions_InventoryItemId",
                table: "FarmOperationTransactions",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_FarmOperationTransactions_RelatedRecordType_RelatedRecordId",
                table: "FarmOperationTransactions",
                columns: new[] { "RelatedRecordType", "RelatedRecordId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FarmOperationTransactions");

            migrationBuilder.DropColumn(
                name: "CurrentCount",
                table: "LivestockBatches");

            migrationBuilder.DropColumn(
                name: "InitialCount",
                table: "LivestockBatches");

            migrationBuilder.DropColumn(
                name: "LifecycleStatus",
                table: "LivestockBatches");

            migrationBuilder.DropColumn(
                name: "CurrentCount",
                table: "CropPlantings");

            migrationBuilder.DropColumn(
                name: "InitialCount",
                table: "CropPlantings");

            migrationBuilder.DropColumn(
                name: "LifecycleStatus",
                table: "CropPlantings");
        }
    }
}
