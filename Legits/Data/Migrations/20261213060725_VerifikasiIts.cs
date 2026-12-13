using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Legits.Data.Migrations
{
    /// <inheritdoc />
    public partial class VerifikasiIts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ItsEmail",
                table: "AspNetUsers",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_ItsEmail",
                table: "AspNetUsers",
                column: "ItsEmail",
                unique: true,
                filter: "[ItsEmail] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_ItsEmail",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "ItsEmail",
                table: "AspNetUsers");
        }
    }
}
