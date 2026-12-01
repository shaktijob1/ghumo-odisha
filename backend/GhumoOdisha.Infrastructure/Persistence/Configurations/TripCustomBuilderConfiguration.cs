using GhumoOdisha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GhumoOdisha.Infrastructure.Persistence.Configurations;

public class TripCustomBuilderConfiguration : IEntityTypeConfiguration<TripCustomBuilder>
{
    public void Configure(EntityTypeBuilder<TripCustomBuilder> builder)
    {
        builder.ToTable("TripCustomBuilders", t =>
        {
            t.HasCheckConstraint("CK_TripCustomBuilder_Nights", "MinNights >= 1 AND MaxNights >= MinNights AND MaxNights <= 30");
            t.HasCheckConstraint("CK_TripCustomBuilder_Persons", "MinPersons >= 1");
            t.HasCheckConstraint("CK_TripCustomBuilder_Train", "TrainTicketPrice >= 0");
        });

        builder.HasKey(b => b.TripId);
        builder.Property(b => b.DestinationName).HasMaxLength(60).IsRequired();
        builder.Property(b => b.TrainTicketPrice).HasColumnType("decimal(10,2)");
        builder.Property(b => b.CreatedAt).HasColumnType("datetime(6)");
        builder.Property(b => b.UpdatedAt).HasColumnType("datetime(6)");

        builder.HasOne(b => b.Trip)
            .WithOne(t => t.CustomBuilder)
            .HasForeignKey<TripCustomBuilder>(b => b.TripId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class CustomTripRatesConfiguration : IEntityTypeConfiguration<CustomTripRates>
{
    public void Configure(EntityTypeBuilder<CustomTripRates> builder)
    {
        builder.ToTable("CustomTripRates", t => t.HasCheckConstraint("CK_CustomTripRates_Values",
            "AgencyChargePerPerson >= 0 AND StayPricePerPersonPerNight >= 0 AND FoodPricePerPersonPerDay >= 0"));

        builder.HasKey(r => r.CustomTripRatesId);
        builder.Property(r => r.AgencyChargePerPerson).HasColumnType("decimal(10,2)");
        builder.Property(r => r.StayPricePerPersonPerNight).HasColumnType("decimal(10,2)");
        builder.Property(r => r.FoodPricePerPersonPerDay).HasColumnType("decimal(10,2)");
        builder.Property(r => r.UpdatedAt).HasColumnType("datetime(6)");
    }
}

public class TripCustomVehicleConfiguration : IEntityTypeConfiguration<TripCustomVehicle>
{
    public void Configure(EntityTypeBuilder<TripCustomVehicle> builder)
    {
        builder.ToTable("TripCustomVehicles", t =>
        {
            t.HasCheckConstraint("CK_TripCustomVehicle_MaxPassengers", "MaxPassengers BETWEEN 1 AND 100");
            t.HasCheckConstraint("CK_TripCustomVehicle_Prices", "PriceFromBhubaneswar >= 0 AND PriceFromDestination >= 0");
        });

        builder.HasKey(v => v.TripCustomVehicleId);
        builder.Property(v => v.Name).HasMaxLength(60).IsRequired();
        builder.Property(v => v.Examples).HasMaxLength(200);
        builder.Property(v => v.PriceFromBhubaneswar).HasColumnType("decimal(10,2)");
        builder.Property(v => v.PriceFromDestination).HasColumnType("decimal(10,2)");

        builder.HasOne(v => v.Trip)
            .WithMany(t => t.CustomVehicles)
            .HasForeignKey(v => v.TripId)
            .OnDelete(DeleteBehavior.Cascade);

        // One category per capacity per trip — "the smallest that fits" is then never ambiguous.
        builder.HasIndex(v => new { v.TripId, v.MaxPassengers }).IsUnique();
    }
}
