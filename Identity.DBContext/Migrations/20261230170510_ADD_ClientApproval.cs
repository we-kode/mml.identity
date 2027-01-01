using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class ADD_ClientApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Devices registered before the approval existed keep their access.
            migrationBuilder.AddColumn<bool>(
                name: "approved",
                schema: "public",
                table: "open_iddict_client_application",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "confirmation",
                schema: "public",
                table: "open_iddict_client_application",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "confirmation_code",
                schema: "public",
                table: "open_iddict_client_application",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "shows_code",
                schema: "public",
                table: "open_iddict_client_application",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "wrong_codes",
                schema: "public",
                table: "open_iddict_client_application",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "setting",
                schema: "public",
                columns: table => new
                {
                    key = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_setting", x => x.key);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "setting",
                schema: "public");

            migrationBuilder.DropColumn(
                name: "approved",
                schema: "public",
                table: "open_iddict_client_application");

            migrationBuilder.DropColumn(
                name: "confirmation",
                schema: "public",
                table: "open_iddict_client_application");

            migrationBuilder.DropColumn(
                name: "confirmation_code",
                schema: "public",
                table: "open_iddict_client_application");

            migrationBuilder.DropColumn(
                name: "shows_code",
                schema: "public",
                table: "open_iddict_client_application");

            migrationBuilder.DropColumn(
                name: "wrong_codes",
                schema: "public",
                table: "open_iddict_client_application");
        }
    }
}
