using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountDeletionRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AdminAuditEntries_Users_TargetUserId",
                table: "AdminAuditEntries");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletionRequestedAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "LoginChallenges",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                // Every challenge before this migration was a login code; an empty string would not parse.
                defaultValue: "Login");

            migrationBuilder.AlterColumn<Guid>(
                name: "TargetUserId",
                table: "AdminAuditEntries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateIndex(
                name: "IX_Users_DeletionRequestedAt",
                table: "Users",
                column: "DeletionRequestedAt");

            migrationBuilder.AddForeignKey(
                name: "FK_AdminAuditEntries_Users_TargetUserId",
                table: "AdminAuditEntries",
                column: "TargetUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AdminAuditEntries_Users_TargetUserId",
                table: "AdminAuditEntries");

            migrationBuilder.DropIndex(
                name: "IX_Users_DeletionRequestedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DeletionRequestedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "LoginChallenges");

            // Entries about purged accounts have no target to restore and would break the NOT NULL foreign key.
            migrationBuilder.Sql("""DELETE FROM "AdminAuditEntries" WHERE "TargetUserId" IS NULL;""");

            migrationBuilder.AlterColumn<Guid>(
                name: "TargetUserId",
                table: "AdminAuditEntries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AdminAuditEntries_Users_TargetUserId",
                table: "AdminAuditEntries",
                column: "TargetUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
