using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Legits.Data.Migrations
{
    /// <inheritdoc />
    public partial class KodeAmbil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PickupCode",
                table: "Orders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Pesanan lama juga dapat kode. 7919 koprima dengan 9000, jadi kodenya tidak kembar.
            migrationBuilder.Sql("UPDATE Orders SET PickupCode = 1000 + (CAST(Id AS bigint) * 7919) % 9000");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PickupCode",
                table: "Orders");
        }
    }
}
