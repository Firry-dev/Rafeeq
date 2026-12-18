using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rafeeq.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class DonationRequestIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RequestIdempotencyKey",
                table: "Donation",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValueSql: "CONVERT(varchar(36), NEWID())");

            migrationBuilder.CreateIndex(
                name: "IX_Donation_RequestIdempotencyKey",
                table: "Donation",
                column: "RequestIdempotencyKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Donation_RequestIdempotencyKey",
                table: "Donation");

            migrationBuilder.DropColumn(
                name: "RequestIdempotencyKey",
                table: "Donation");
        }
    }
}
