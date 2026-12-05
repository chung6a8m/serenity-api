using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SerenityApi.Authentication.Migrations
{
    /// <inheritdoc />
    public partial class OpenIddict8Preview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM (
                    SELECT Id AS StoreId FROM auth.OpenIddictApplications
                    UNION ALL SELECT Id FROM auth.OpenIddictAuthorizations
                    UNION ALL SELECT ApplicationId FROM auth.OpenIddictAuthorizations
                    UNION ALL SELECT Id FROM auth.OpenIddictScopes
                    UNION ALL SELECT Id FROM auth.OpenIddictTokens
                    UNION ALL SELECT ApplicationId FROM auth.OpenIddictTokens
                    UNION ALL SELECT AuthorizationId FROM auth.OpenIddictTokens
                ) AS identifiers WHERE DATALENGTH(StoreId) > 200)
                    THROW 51000, 'OpenIddict store identifier exceeds 100 UTF-16 code units.', 1;
                """);

            DropIdentifierConstraints(migrationBuilder);

            migrationBuilder.AlterColumn<string>(
                name: "AuthorizationId",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(100)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ApplicationId",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(100)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AddColumn<string>(
                name: "SessionId",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(100)",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictScopes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AlterColumn<string>(
                name: "ApplicationId",
                schema: "auth",
                table: "OpenIddictAuthorizations",
                type: "nvarchar(100)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictAuthorizations",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictApplications",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            AddIdentifierConstraints(migrationBuilder);

            migrationBuilder.CreateTable(
                name: "OpenIddictResources",
                schema: "auth",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Descriptions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DisplayNames = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Properties = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpenIddictResources", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OpenIddictSessions",
                schema: "auth",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ApplicationId = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    AuthorizationId = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    ConcurrencyToken = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LoginId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Properties = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Subject = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpenIddictSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OpenIddictSessions_OpenIddictApplications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "auth",
                        principalTable: "OpenIddictApplications",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OpenIddictSessions_OpenIddictAuthorizations_AuthorizationId",
                        column: x => x.AuthorizationId,
                        principalSchema: "auth",
                        principalTable: "OpenIddictAuthorizations",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_OpenIddictTokens_SessionId",
                schema: "auth",
                table: "OpenIddictTokens",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_OpenIddictResources_Name",
                schema: "auth",
                table: "OpenIddictResources",
                column: "Name",
                unique: true,
                filter: "[Name] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OpenIddictSessions_ApplicationId",
                schema: "auth",
                table: "OpenIddictSessions",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_OpenIddictSessions_AuthorizationId",
                schema: "auth",
                table: "OpenIddictSessions",
                column: "AuthorizationId");

            migrationBuilder.CreateIndex(
                name: "IX_OpenIddictSessions_LoginId",
                schema: "auth",
                table: "OpenIddictSessions",
                column: "LoginId");

            migrationBuilder.AddForeignKey(
                name: "FK_OpenIddictTokens_OpenIddictSessions_SessionId",
                schema: "auth",
                table: "OpenIddictTokens",
                column: "SessionId",
                principalSchema: "auth",
                principalTable: "OpenIddictSessions",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OpenIddictTokens_OpenIddictSessions_SessionId",
                schema: "auth",
                table: "OpenIddictTokens");

            migrationBuilder.DropTable(
                name: "OpenIddictResources",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "OpenIddictSessions",
                schema: "auth");

            migrationBuilder.DropIndex(
                name: "IX_OpenIddictTokens_SessionId",
                schema: "auth",
                table: "OpenIddictTokens");

            migrationBuilder.DropColumn(
                name: "SessionId",
                schema: "auth",
                table: "OpenIddictTokens");

            DropIdentifierConstraints(migrationBuilder);

            migrationBuilder.AlterColumn<string>(
                name: "AuthorizationId",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ApplicationId",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictTokens",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictScopes",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "ApplicationId",
                schema: "auth",
                table: "OpenIddictAuthorizations",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictAuthorizations",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                schema: "auth",
                table: "OpenIddictApplications",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            AddIdentifierConstraints(migrationBuilder);
        }

        private static readonly (string Child, string Parent, string Column)[] StoreReferences =
        [
            ("OpenIddictAuthorizations", "OpenIddictApplications", "ApplicationId"),
            ("OpenIddictTokens", "OpenIddictApplications", "ApplicationId"),
            ("OpenIddictTokens", "OpenIddictAuthorizations", "AuthorizationId"),
        ];

        private static readonly string[] StoreTables =
            ["OpenIddictApplications", "OpenIddictAuthorizations", "OpenIddictScopes", "OpenIddictTokens"];

        private static void DropIdentifierConstraints(MigrationBuilder migrationBuilder)
        {
            foreach (var (child, parent, column) in StoreReferences)
                migrationBuilder.DropForeignKey($"FK_{child}_{parent}_{column}", child, "auth");
            foreach (var table in StoreTables)
                migrationBuilder.DropPrimaryKey($"PK_{table}", table, "auth");
        }

        private static void AddIdentifierConstraints(MigrationBuilder migrationBuilder)
        {
            foreach (var table in StoreTables)
                migrationBuilder.AddPrimaryKey($"PK_{table}", table, "Id", "auth");
            foreach (var (child, parent, column) in StoreReferences)
                migrationBuilder.AddForeignKey($"FK_{child}_{parent}_{column}", child, column, parent,
                    schema: "auth", principalSchema: "auth", principalColumn: "Id");
        }
    }
}
