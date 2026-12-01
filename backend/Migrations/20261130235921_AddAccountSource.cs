using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "Accounts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // Backfill. Before this column, a statement account was one with no Plaid item and IncludeInTotals
            // false; the only other account without a Plaid item is the seeded sample.
            migrationBuilder.Sql("""
                UPDATE "Accounts" SET "Source" = 'Plaid' WHERE "PlaidItemId" IS NOT NULL;
                UPDATE "Accounts" SET "Source" = 'Statement'
                WHERE "PlaidItemId" IS NULL
                  AND (NOT "IncludeInTotals"
                       OR EXISTS (SELECT 1 FROM "Transactions" t
                                  WHERE t."AccountId" = "Accounts"."Id" AND t."Source" = 'PdfUpload'));
                UPDATE "Accounts" SET "Source" = 'Sample' WHERE "Source" = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Source",
                table: "Accounts");
        }
    }
}
