using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Marketplace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequestsOffersAndNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.EnsureSchema(
                name: "requests");

            migrationBuilder.AlterColumn<Guid>(
                name: "PriceVersionId",
                schema: "pricing",
                table: "Quotes",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<Guid>(
                name: "SourceOfferId",
                schema: "pricing",
                table: "Quotes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeadLetteredAtUtc",
                schema: "platform",
                table: "OutboxMessages",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextAttemptAtUtc",
                schema: "platform",
                table: "OutboxMessages",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Deliveries",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    RecipientUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SentAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Deliveries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Requests",
                schema: "requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConsumerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Region = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CountryCode = table.Column<string>(type: "nchar(2)", fixedLength: true, maxLength: 2, nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: false),
                    Longitude = table.Column<double>(type: "float", nullable: false),
                    PreferredDate = table.Column<DateOnly>(type: "date", nullable: true),
                    BudgetMin = table.Column<long>(type: "bigint", nullable: true),
                    BudgetMax = table.Column<long>(type: "bigint", nullable: true),
                    Currency = table.Column<string>(type: "nchar(3)", fixedLength: true, maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AcceptedOfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastMatchedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Requests_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "catalog",
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Requests_Users_ConsumerUserId",
                        column: x => x.ConsumerUserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Offers",
                schema: "requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProviderName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nchar(3)", fixedLength: true, maxLength: 3, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    Included = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Exclusions = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ValidUntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    QuoteId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Offers_Providers_ProviderId",
                        column: x => x.ProviderId,
                        principalSchema: "providers",
                        principalTable: "Providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Offers_Quotes_QuoteId",
                        column: x => x.QuoteId,
                        principalSchema: "pricing",
                        principalTable: "Quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Offers_Requests_RequestId",
                        column: x => x.RequestId,
                        principalSchema: "requests",
                        principalTable: "Requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Offers_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalSchema: "catalog",
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestMatches",
                schema: "requests",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MatchedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestMatches", x => new { x.RequestId, x.ProviderId });
                    table.ForeignKey(
                        name: "FK_RequestMatches_Providers_ProviderId",
                        column: x => x.ProviderId,
                        principalSchema: "providers",
                        principalTable: "Providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RequestMatches_Requests_RequestId",
                        column: x => x.RequestId,
                        principalSchema: "requests",
                        principalTable: "Requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Quotes_SourceOfferId",
                schema: "pricing",
                table: "Quotes",
                column: "SourceOfferId",
                unique: true,
                filter: "[SourceOfferId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_EventId_Kind_RecipientUserId",
                schema: "notifications",
                table: "Deliveries",
                columns: new[] { "EventId", "Kind", "RecipientUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_RecipientUserId_SentAtUtc",
                schema: "notifications",
                table: "Deliveries",
                columns: new[] { "RecipientUserId", "SentAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Offers_ProviderId_CreatedAtUtc",
                schema: "requests",
                table: "Offers",
                columns: new[] { "ProviderId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Offers_QuoteId",
                schema: "requests",
                table: "Offers",
                column: "QuoteId");

            migrationBuilder.CreateIndex(
                name: "IX_Offers_ServiceId",
                schema: "requests",
                table: "Offers",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "UX_Offers_OneAcceptedPerRequest",
                schema: "requests",
                table: "Offers",
                column: "RequestId",
                unique: true,
                filter: "[Status] = 'Accepted'");

            migrationBuilder.CreateIndex(
                name: "UX_Offers_OneLivePerProvider",
                schema: "requests",
                table: "Offers",
                columns: new[] { "RequestId", "ProviderId" },
                unique: true,
                filter: "[Status] IN ('Sent', 'Accepted')");

            migrationBuilder.CreateIndex(
                name: "IX_RequestMatches_ProviderId_MatchedAtUtc",
                schema: "requests",
                table: "RequestMatches",
                columns: new[] { "ProviderId", "MatchedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Requests_CategoryId",
                schema: "requests",
                table: "Requests",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Requests_ConsumerUserId_CreatedAtUtc",
                schema: "requests",
                table: "Requests",
                columns: new[] { "ConsumerUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Requests_Status_ExpiresAtUtc",
                schema: "requests",
                table: "Requests",
                columns: new[] { "Status", "ExpiresAtUtc" });

            // Events queued before the dispatcher existed were never meant to be delivered:
            // sending emails now about bookings made days ago would only confuse people.
            migrationBuilder.Sql("UPDATE [platform].[OutboxMessages] SET [ProcessedAtUtc] = SYSDATETIMEOFFSET() WHERE [ProcessedAtUtc] IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Deliveries",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "Offers",
                schema: "requests");

            migrationBuilder.DropTable(
                name: "RequestMatches",
                schema: "requests");

            migrationBuilder.DropTable(
                name: "Requests",
                schema: "requests");

            migrationBuilder.DropIndex(
                name: "IX_Quotes_SourceOfferId",
                schema: "pricing",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "SourceOfferId",
                schema: "pricing",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "DeadLetteredAtUtc",
                schema: "platform",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                schema: "platform",
                table: "OutboxMessages");

            migrationBuilder.AlterColumn<Guid>(
                name: "PriceVersionId",
                schema: "pricing",
                table: "Quotes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);
        }
    }
}
