using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhumoOdisha.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CustomTripStayPerPerson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomTripRates_Values",
                table: "CustomTripRates");

            // A saved per-room price becomes the same per-person price (₹1,400 a room for 2 → ₹700 each),
            // so renaming the column doesn't double anyone's stay. Done before PersonsPerRoom is dropped.
            migrationBuilder.Sql(
                "UPDATE CustomTripRates SET StayPricePerRoomPerNight = ROUND(StayPricePerRoomPerNight / GREATEST(PersonsPerRoom, 1), 2);");

            migrationBuilder.DropColumn(
                name: "PersonsPerRoom",
                table: "CustomTripRates");

            migrationBuilder.RenameColumn(
                name: "StayPricePerRoomPerNight",
                table: "CustomTripRates",
                newName: "StayPricePerPersonPerNight");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomTripRates_Values",
                table: "CustomTripRates",
                sql: "AgencyChargePerPerson >= 0 AND StayPricePerPersonPerNight >= 0 AND FoodPricePerPersonPerDay >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomTripRates_Values",
                table: "CustomTripRates");

            migrationBuilder.RenameColumn(
                name: "StayPricePerPersonPerNight",
                table: "CustomTripRates",
                newName: "StayPricePerRoomPerNight");

            migrationBuilder.AddColumn<int>(
                name: "PersonsPerRoom",
                table: "CustomTripRates",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomTripRates_Values",
                table: "CustomTripRates",
                sql: "AgencyChargePerPerson >= 0 AND StayPricePerRoomPerNight >= 0 AND FoodPricePerPersonPerDay >= 0 AND PersonsPerRoom >= 1");
        }
    }
}
