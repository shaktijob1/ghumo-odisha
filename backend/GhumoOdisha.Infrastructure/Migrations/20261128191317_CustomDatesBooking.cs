using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhumoOdisha.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CustomDatesBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomBandMaxPersons",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CustomBandMinPersons",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CustomEndDate",
                table: "Bookings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CustomNights",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CustomPackageTotal",
                table: "Bookings",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CustomStartDate",
                table: "Bookings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCustom",
                table: "Bookings",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "TripCustomDurations",
                columns: table => new
                {
                    TripCustomDurationId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    TripId = table.Column<int>(type: "int", nullable: false),
                    Nights = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripCustomDurations", x => x.TripCustomDurationId);
                    table.CheckConstraint("CK_TripCustomDuration_Nights", "Nights BETWEEN 1 AND 30");
                    table.ForeignKey(
                        name: "FK_TripCustomDurations_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "TripId",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TripCustomPriceBands",
                columns: table => new
                {
                    TripCustomPriceBandId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    TripCustomDurationId = table.Column<int>(type: "int", nullable: false),
                    MinPersons = table.Column<int>(type: "int", nullable: false),
                    MaxPersons = table.Column<int>(type: "int", nullable: false),
                    TotalPrice = table.Column<decimal>(type: "decimal(10,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripCustomPriceBands", x => x.TripCustomPriceBandId);
                    table.CheckConstraint("CK_TripCustomPriceBand_Persons", "MinPersons >= 1 AND MaxPersons >= MinPersons");
                    table.CheckConstraint("CK_TripCustomPriceBand_TotalPrice", "TotalPrice > 0");
                    table.ForeignKey(
                        name: "FK_TripCustomPriceBands_TripCustomDurations_TripCustomDurationId",
                        column: x => x.TripCustomDurationId,
                        principalTable: "TripCustomDurations",
                        principalColumn: "TripCustomDurationId",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_IsCustom_CustomStartDate",
                table: "Bookings",
                columns: new[] { "IsCustom", "CustomStartDate" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Booking_CustomDates",
                table: "Bookings",
                sql: "IsCustom = 0 OR (CustomStartDate IS NOT NULL AND CustomEndDate IS NOT NULL AND CustomNights IS NOT NULL AND TripDateSlotId IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_TripCustomDurations_TripId_Nights",
                table: "TripCustomDurations",
                columns: new[] { "TripId", "Nights" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripCustomPriceBands_TripCustomDurationId_MinPersons",
                table: "TripCustomPriceBands",
                columns: new[] { "TripCustomDurationId", "MinPersons" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TripCustomPriceBands");

            migrationBuilder.DropTable(
                name: "TripCustomDurations");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_IsCustom_CustomStartDate",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Booking_CustomDates",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomBandMaxPersons",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomBandMinPersons",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomEndDate",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomNights",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomPackageTotal",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CustomStartDate",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "IsCustom",
                table: "Bookings");
        }
    }
}
