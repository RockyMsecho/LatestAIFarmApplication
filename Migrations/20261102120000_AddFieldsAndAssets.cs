using FarmManagement.API.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FarmManagement.API.Migrations
{
    /// <summary>
    /// Adds the FarmFields and FarmAssets tables (saved on the server instead of only in the browser).
    /// Guarded with IF OBJECT_ID so it is safe to run if a table was already created by hand.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261102120000_AddFieldsAndAssets")]
    public partial class AddFieldsAndAssets : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[FarmFields]', N'U') IS NULL
BEGIN
    CREATE TABLE [FarmFields] (
        [Id] int NOT NULL IDENTITY(1,1),
        [FarmId] int NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Size] nvarchar(100) NOT NULL,
        [Crop] nvarchar(200) NOT NULL,
        [Stage] nvarchar(100) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [IsVoided] bit NOT NULL,
        [VoidedAt] datetime2 NULL,
        [VoidedBy] nvarchar(max) NULL,
        [VoidReason] nvarchar(max) NULL,
        CONSTRAINT [PK_FarmFields] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FarmFields_Farms_FarmId] FOREIGN KEY ([FarmId]) REFERENCES [Farms] ([Id])
    );
    CREATE INDEX [IX_FarmFields_FarmId] ON [FarmFields] ([FarmId]);
END");

            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[FarmAssets]', N'U') IS NULL
BEGIN
    CREATE TABLE [FarmAssets] (
        [Id] int NOT NULL IDENTITY(1,1),
        [FarmId] int NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Type] nvarchar(100) NOT NULL,
        [Location] nvarchar(200) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [IsVoided] bit NOT NULL,
        [VoidedAt] datetime2 NULL,
        [VoidedBy] nvarchar(max) NULL,
        [VoidReason] nvarchar(max) NULL,
        CONSTRAINT [PK_FarmAssets] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FarmAssets_Farms_FarmId] FOREIGN KEY ([FarmId]) REFERENCES [Farms] ([Id])
    );
    CREATE INDEX [IX_FarmAssets_FarmId] ON [FarmAssets] ([FarmId]);
END");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF OBJECT_ID(N'[FarmAssets]', N'U') IS NOT NULL DROP TABLE [FarmAssets];");
            migrationBuilder.Sql("IF OBJECT_ID(N'[FarmFields]', N'U') IS NOT NULL DROP TABLE [FarmFields];");
        }
    }
}
