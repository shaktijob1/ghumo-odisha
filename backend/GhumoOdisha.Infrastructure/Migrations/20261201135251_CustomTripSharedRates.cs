using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhumoOdisha.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CustomTripSharedRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TripCustomBuilder_Amounts",
                table: "TripCustomBuilders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TripCustomBuilder_Persons",
                table: "TripCustomBuilders");

            migrationBuilder.DropColumn(
                name: "AgencyChargePerPerson",
                table: "TripCustomBuilders");

            migrationBuilder.DropColumn(
                name: "FoodPricePerPersonPerDay",
                table: "TripCustomBuilders");

            migrationBuilder.DropColumn(
                name: "PersonsPerRoom",
                table: "TripCustomBuilders");

            migrationBuilder.DropColumn(
                name: "StayPricePerRoomPerNight",
                table: "TripCustomBuilders");

            migrationBuilder.CreateTable(
                name: "CustomTripRates",
                columns: table => new
                {
                    CustomTripRatesId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    AgencyChargePerPerson = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    StayPricePerRoomPerNight = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    PersonsPerRoom = table.Column<int>(type: "int", nullable: false),
                    FoodPricePerPersonPerDay = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomTripRates", x => x.CustomTripRatesId);
                    table.CheckConstraint("CK_CustomTripRates_Values", "AgencyChargePerPerson >= 0 AND StayPricePerRoomPerNight >= 0 AND FoodPricePerPersonPerDay >= 0 AND PersonsPerRoom >= 1");
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TripCustomBuilder_Persons",
                table: "TripCustomBuilders",
                sql: "MinPersons >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TripCustomBuilder_Train",
                table: "TripCustomBuilders",
                sql: "TrainTicketPrice >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomTripRates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TripCustomBuilder_Persons",
                table: "TripCustomBuilders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TripCustomBuilder_Train",
                table: "TripCustomBuilders");

            migrationBuilder.AddColumn<decimal>(
                name: "AgencyChargePerPerson",
                table: "TripCustomBuilders",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FoodPricePerPersonPerDay",
                table: "TripCustomBuilders",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "PersonsPerRoom",
                table: "TripCustomBuilders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "StayPricePerRoomPerNight",
                table: "TripCustomBuilders",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TripCustomBuilder_Amounts",
                table: "TripCustomBuilders",
                sql: "AgencyChargePerPerson >= 0 AND TrainTicketPrice >= 0 AND StayPricePerRoomPerNight >= 0 AND FoodPricePerPersonPerDay >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TripCustomBuilder_Persons",
                table: "TripCustomBuilders",
                sql: "MinPersons >= 1 AND PersonsPerRoom >= 1");
        }
    }
}
