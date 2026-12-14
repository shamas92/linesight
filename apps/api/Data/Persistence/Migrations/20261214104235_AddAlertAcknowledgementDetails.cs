using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProcessLens.Api.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAlertAcknowledgementDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "acknowledged_by",
                table: "alerts",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "acknowledgement_comment",
                table: "alerts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "acknowledged_by",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "acknowledgement_comment",
                table: "alerts");
        }
    }
}
