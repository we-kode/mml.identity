using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Identity.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class ADD_ClientActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "client_activity",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_activity", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_activity_day",
                schema: "public",
                table: "client_activity",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "ix_client_activity_kind_day",
                schema: "public",
                table: "client_activity",
                columns: ["kind", "day"]);

            // Registrations of the existing clients are known from their registration date.
            migrationBuilder.Sql(
                """
                INSERT INTO public.client_activity (day, kind)
                SELECT registration_date::date, 0
                FROM public.open_iddict_client_application
                WHERE coalesce(permissions, '') <> ''
                  AND trim(device_identifier) <> ''
                  AND registration_date >= '2000-01-01';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_activity",
                schema: "public");
        }
    }
}
