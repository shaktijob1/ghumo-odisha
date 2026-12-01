using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhumoOdisha.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CustomTripBuilder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomDeparture",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomDeparturePlace",
                table: "Bookings",
                type: "varchar(60)",
                maxLength: 60,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<bool>(
                name: "CustomFoodIncluded",
                table: "Bookings",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomPriceBreakdown",
                table: "Bookings",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<bool>(
                name: "CustomStayIncluded",
                table: "Bookings",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CustomTrainIncluded",
                table: "Bookings",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CustomTransport",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomVehicleName",
                table: "Bookings",
                type: "varchar(60)",
                maxLength: 60,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TripCustomBuilders",
                columns: table => new
                {
                    TripId = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    DestinationName = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MinNights = table.Column<int>(type: "int", nullable: false),
                    MaxNights = table.Column<int>(type: "int", nullable: false),
                    MinPersons = table.Column<int>(type: "int", nullable: false),
                    AgencyChargePerPerson = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    TrainTicketPrice = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    TrainTicketPerPerson = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AddLocalVehicleWithTrain = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    StayPricePerRoomPerNight = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    PersonsPerRoom = table.Column<int>(type: "int", nullable: false),
                    FoodPricePerPersonPerDay = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripCustomBuilders", x => x.TripId);
                    table.CheckConstraint("CK_TripCustomBuilder_Amounts", "AgencyChargePerPerson >= 0 AND TrainTicketPrice >= 0 AND StayPricePerRoomPerNight >= 0 AND FoodPricePerPersonPerDay >= 0");
                    table.CheckConstraint("CK_TripCustomBuilder_Nights", "MinNights >= 1 AND MaxNights >= MinNights AND MaxNights <= 30");
                    table.CheckConstraint("CK_TripCustomBuilder_Persons", "MinPersons >= 1 AND PersonsPerRoom >= 1");
                    table.ForeignKey(
                        name: "FK_TripCustomBuilders_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "TripId",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TripCustomVehicles",
                columns: table => new
                {
                    TripCustomVehicleId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    TripId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MaxPassengers = table.Column<int>(type: "int", nullable: false),
                    Examples = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PriceFromBhubaneswar = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    PriceFromDestination = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripCustomVehicles", x => x.TripCustomVehicleId);
                    table.CheckConstraint("CK_TripCustomVehicle_MaxPassengers", "MaxPassengers BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_TripCustomVehicle_Prices", "PriceFromBhubaneswar >= 0 AND PriceFromDestination >= 0");
                    table.ForeignKey(
                        name: "FK_TripCustomVehicles_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "TripId",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_TripCustomVehicles_TripId_MaxPassengers",
                table: "TripCustomVehicles",
                columns: new[] { "TripId", "MaxPassengers" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TripCustomBuilders");

            migrationBuilder.DropTable(
                name: "TripCustomVehicles");

            migrationBuilder.DropColumn(
                name: "CustomDeparture",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomDeparturePlace",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomFoodIncluded",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomPriceBreakdown",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomStayIncluded",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomTrainIncluded",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomTransport",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomVehicleName",
                table: "Bookings");
        }
    }
}
