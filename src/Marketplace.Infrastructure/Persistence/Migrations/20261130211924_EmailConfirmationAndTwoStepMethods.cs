using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Marketplace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmailConfirmationAndTwoStepMethods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TwoFactorMethod",
                schema: "identity",
                table: "Accounts",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SandboxEmails",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    To = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TextBody = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SentAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SandboxEmails", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SandboxEmails_To_Id",
                schema: "platform",
                table: "SandboxEmails",
                columns: new[] { "To", "Id" });

            // Accounts created before email confirmation existed are treated as confirmed,
            // so nobody who could sign in yesterday is locked out today.
            migrationBuilder.Sql("UPDATE [identity].[Accounts] SET [EmailConfirmed] = 1 WHERE [EmailConfirmed] = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SandboxEmails",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "TwoFactorMethod",
                schema: "identity",
                table: "Accounts");
        }
    }
}
