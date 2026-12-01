using GhumoOdisha.Application.Bookings;
using GhumoOdisha.Application.Bookings.Dtos;
using GhumoOdisha.Application.Contact;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Application.Trips;
using GhumoOdisha.Domain.Entities;
using GhumoOdisha.Domain.Enums;
using GhumoOdisha.Infrastructure.Persistence;
using GhumoOdisha.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GhumoOdisha.Tests;

/// <summary>
/// Admin → Trip → delete a pickup point. Bookings keep pointing at the place they were picked up from,
/// and the database refuses to delete a row they reference — so a used point is archived (hidden
/// everywhere it's offered), while an unused one is deleted outright. Real MySQL, no mocks.
/// </summary>
public class PickupPointDeleteTests
{
    private static BookingService Bookings(GhumoOdishaDbContext db) =>
        new(db, new FakeRazorpayService(), new FakeWhatsAppService(),
            Options.Create(new OrganizerContactOptions { WhatsAppNumber = "919000000000" }),
            NullLogger<BookingService>.Instance);

    private static async Task<(Trip Trip, TripDateSlot Slot, PickupPoint Used, PickupPoint Unused, Customer Customer)> SeedAsync(GhumoOdishaDbContext db)
    {
        var now = DateTime.UtcNow;
        var trip = new Trip { Title = $"Pickup Trip {Guid.NewGuid():N}", Description = "Automated test trip.", AmountPerPerson = 1000m, Status = TripStatus.Active, CreatedAt = now, UpdatedAt = now };
        db.Trips.Add(trip);
        await db.SaveChangesAsync();

        var slot = new TripDateSlot
        {
            TripId = trip.TripId, StartDate = DateOnly.FromDateTime(now.AddDays(20)), EndDate = DateOnly.FromDateTime(now.AddDays(22)),
            TotalSeats = 10, AvailableSeats = 10, Status = TripDateSlotStatus.Active, CreatedAt = now, UpdatedAt = now
        };
        var used = new PickupPoint { TripId = trip.TripId, Location = "Master Canteen", Time = "21:00", DisplayOrder = 1, CreatedAt = now };
        var unused = new PickupPoint { TripId = trip.TripId, Location = "Patia Square", Time = "21:30", DisplayOrder = 2, CreatedAt = now };
        var customer = new Customer { Name = "Pickup Customer", PhoneNumber = TestDb.RandomPhoneNumber(), IsVerified = true, CreatedAt = now, UpdatedAt = now };
        db.AddRange(slot, used, unused, customer);
        await db.SaveChangesAsync();
        return (trip, slot, used, unused, customer);
    }

    [Fact]
    public async Task DeletingAPointABookingUsed_ArchivesIt_AndTheBookingStillShowsIt()
    {
        await using var db = TestDb.CreateContext();
        var (trip, slot, used, unused, customer) = await SeedAsync(db);
        var result = await Bookings(db).RequestBookingAsync(customer.CustomerId,
            new CreateBookingRequest(trip.TripId, slot.TripDateSlotId, 2, null, AgreedToTerms: true, PickupPointId: used.PickupPointId));
        var trips = new TripService(db, null!);

        // Used to fail with a foreign-key error (HTTP 500).
        await trips.DeletePickupPointAsync(used.PickupPointId);

        db.ChangeTracker.Clear();
        Assert.True((await db.PickupPoints.SingleAsync(p => p.PickupPointId == used.PickupPointId)).IsArchived);
        // Gone from the trip page and the admin trip editor…
        Assert.Equal(["Patia Square"], (await trips.GetTripDetailAsync(trip.TripId)).PickupPoints.Select(p => p.Location));
        Assert.Equal(["Patia Square"], (await trips.GetAdminTripDetailAsync(trip.TripId)).PickupPoints.Select(p => p.Location));
        // …but the booking still says where the group is picked up.
        var booking = await Bookings(db).GetAdminBookingDetailAsync(result.Booking.BookingId);
        Assert.Equal("Master Canteen", booking.PickupPointLocation);

        // It can't be chosen for a new booking, edited or deleted again.
        var other = new Customer { Name = "Second", PhoneNumber = TestDb.RandomPhoneNumber(), IsVerified = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        db.Customers.Add(other);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<NotFoundException>(() => Bookings(db).RequestBookingAsync(other.CustomerId,
            new CreateBookingRequest(trip.TripId, slot.TripDateSlotId, 1, null, AgreedToTerms: true, PickupPointId: used.PickupPointId)));
        await Assert.ThrowsAsync<NotFoundException>(() => trips.DeletePickupPointAsync(used.PickupPointId));
        Assert.True(await db.PickupPoints.AnyAsync(p => p.PickupPointId == unused.PickupPointId));
    }

    [Fact]
    public async Task DeletingAnUnusedPoint_RemovesItCompletely()
    {
        await using var db = TestDb.CreateContext();
        var (trip, _, _, unused, _) = await SeedAsync(db);

        await new TripService(db, null!).DeletePickupPointAsync(unused.PickupPointId);

        db.ChangeTracker.Clear();
        Assert.False(await db.PickupPoints.AnyAsync(p => p.PickupPointId == unused.PickupPointId));
        Assert.Equal(["Master Canteen"], (await new TripService(db, null!).GetTripDetailAsync(trip.TripId)).PickupPoints.Select(p => p.Location));
    }
}
