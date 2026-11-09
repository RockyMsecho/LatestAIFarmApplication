using FarmManagement.API.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore;

#nullable disable

namespace FarmManagement.API.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260928213000_AddPasswordResetFields")]
    public partial class AddPasswordResetFields : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Idempotent on purpose: some databases already received these columns
            // (manual script / earlier build) without a __EFMigrationsHistory row,
            // so a plain AddColumn fails with "Column names ... must be unique".
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Users', N'PasswordResetTokenHash') IS NULL
    ALTER TABLE [Users] ADD [PasswordResetTokenHash] nvarchar(64) NULL;");

            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Users', N'PasswordResetTokenExpiresUtc') IS NULL
    ALTER TABLE [Users] ADD [PasswordResetTokenExpiresUtc] datetime2 NULL;");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Users_PasswordResetTokenHash'
                 AND object_id = OBJECT_ID(N'[Users]'))
    CREATE INDEX [IX_Users_PasswordResetTokenHash] ON [Users] ([PasswordResetTokenHash]);");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_PasswordResetTokenHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordResetTokenHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordResetTokenExpiresUtc",
                table: "Users");
        }
    }
}
