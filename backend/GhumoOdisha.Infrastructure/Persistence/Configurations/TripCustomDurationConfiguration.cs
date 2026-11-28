using GhumoOdisha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GhumoOdisha.Infrastructure.Persistence.Configurations;

public class TripCustomDurationConfiguration : IEntityTypeConfiguration<TripCustomDuration>
{
    public void Configure(EntityTypeBuilder<TripCustomDuration> builder)
    {
        builder.ToTable("TripCustomDurations", t => t.HasCheckConstraint("CK_TripCustomDuration_Nights", "Nights BETWEEN 1 AND 30"));

        builder.HasKey(d => d.TripCustomDurationId);
        builder.Property(d => d.CreatedAt).HasColumnType("datetime(6)");
        builder.Property(d => d.UpdatedAt).HasColumnType("datetime(6)");

        builder.HasOne(d => d.Trip)
            .WithMany(t => t.CustomDurations)
            .HasForeignKey(d => d.TripId)
            .OnDelete(DeleteBehavior.Cascade);

        // One row per length per trip.
        builder.HasIndex(d => new { d.TripId, d.Nights }).IsUnique();
    }
}

public class TripCustomPriceBandConfiguration : IEntityTypeConfiguration<TripCustomPriceBand>
{
    public void Configure(EntityTypeBuilder<TripCustomPriceBand> builder)
    {
        builder.ToTable("TripCustomPriceBands", t =>
        {
            t.HasCheckConstraint("CK_TripCustomPriceBand_Persons", "MinPersons >= 1 AND MaxPersons >= MinPersons");
            t.HasCheckConstraint("CK_TripCustomPriceBand_TotalPrice", "TotalPrice > 0");
        });

        builder.HasKey(b => b.TripCustomPriceBandId);
        builder.Property(b => b.TotalPrice).HasColumnType("decimal(10,2)");

        builder.HasOne(b => b.Duration)
            .WithMany(d => d.PriceBands)
            .HasForeignKey(b => b.TripCustomDurationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(b => new { b.TripCustomDurationId, b.MinPersons });
    }
}
