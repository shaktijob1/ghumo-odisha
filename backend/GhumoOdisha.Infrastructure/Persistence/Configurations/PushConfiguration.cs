using GhumoOdisha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GhumoOdisha.Infrastructure.Persistence.Configurations;

public class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("PushSubscriptions");
        builder.HasKey(s => s.PushSubscriptionId);
        builder.Property(s => s.Endpoint).IsRequired().HasMaxLength(700);
        builder.Property(s => s.P256dh).IsRequired().HasMaxLength(200);
        builder.Property(s => s.Auth).IsRequired().HasMaxLength(100);
        builder.Property(s => s.CreatedAt).HasColumnType("datetime(6)");
        builder.Property(s => s.LastSentAt).HasColumnType("datetime(6)");
        builder.HasIndex(s => s.Endpoint).IsUnique();
        builder.HasIndex(s => s.CustomerId);
    }
}

public class PushNotificationConfiguration : IEntityTypeConfiguration<PushNotification>
{
    public void Configure(EntityTypeBuilder<PushNotification> builder)
    {
        builder.ToTable("PushNotifications");
        builder.HasKey(n => n.PushNotificationId);
        builder.Property(n => n.Title).IsRequired().HasMaxLength(80);
        builder.Property(n => n.Body).IsRequired().HasMaxLength(250);
        builder.Property(n => n.Url).HasMaxLength(300);
        builder.Property(n => n.SentAt).HasColumnType("datetime(6)");
        builder.HasIndex(n => n.SentAt);
    }
}
