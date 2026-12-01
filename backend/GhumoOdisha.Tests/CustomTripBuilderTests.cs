using GhumoOdisha.Application.Bookings;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Contact;
using GhumoOdisha.Application.CustomDates;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Application.Payments;
using GhumoOdisha.Domain.Entities;
using GhumoOdisha.Domain.Enums;
using GhumoOdisha.Infrastructure.Persistence;
using GhumoOdisha.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GhumoOdisha.Tests;

/// <summary>
/// "Customize your trip" (Koraput) pricing: vehicle by group size and departure, train, stay, food and
/// the ₹500/person agency charge — the pure calculation, then the real booking path against MySQL.
/// </summary>
public class CustomTripBuilderTests
{
    private const decimal Advance = 499m;

    private static readonly BuilderSettings Koraput = new("Koraput", 1, 3, 1,
        AgencyChargePerPerson: 500m, TrainTicketPrice: 3_000m, TrainTicketPerPerson: false, AddLocalVehicleWithTrain: false,
        StayPricePerPersonPerNight: 700m, FoodPricePerPersonPerDay: 600m, AllowDestinationStart: true);

    private static readonly BuilderVehicle[] Vehicles = CustomTripBuilderService.Defaults.Vehicles
        .Select(v => new BuilderVehicle(v.Name, v.MaxPassengers, v.Examples, v.PriceFromBhubaneswar, v.PriceFromDestination))
        .ToArray();

    private static BuilderChoice FromBbsr(CustomTripTransport transport, bool stay = true, bool food = true) =>
        new(CustomTripDeparture.Bhubaneswar, transport, false, stay, food);

    private static BuilderChoice FromKoraput(bool train, bool stay = true, bool food = true) =>
        new(CustomTripDeparture.Destination, null, train, stay, food);

    // ---------- Vehicle recommendation ----------

    [Theory]
    [InlineData(1, "5 Seater")]
    [InlineData(2, "5 Seater")]
    [InlineData(4, "5 Seater")]
    [InlineData(5, "7 Seater")]
    [InlineData(6, "7 Seater")]
    [InlineData(7, "13 Seater AC Traveller")]
    [InlineData(8, "13 Seater AC Traveller")]
    [InlineData(10, "13 Seater AC Traveller")]
    [InlineData(12, "13 Seater AC Traveller")]
    [InlineData(13, "17 Seater AC Traveller")]
    [InlineData(16, "17 Seater AC Traveller")]
    public void Recommend_PicksTheSmallestVehicleThatFitsEveryone(int persons, string expected)
    {
        var vehicle = CustomTripBuilderPricing.Recommend(Vehicles, persons);

        Assert.NotNull(vehicle);
        Assert.Equal(expected, vehicle.Name);
        Assert.True(vehicle.MaxPassengers >= persons);
    }

    [Fact]
    public void Recommend_IgnoresTheOrderVehiclesAreListedIn()
    {
        Assert.Equal("7 Seater", CustomTripBuilderPricing.Recommend(Vehicles.Reverse().ToArray(), 5)!.Name);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(0)]
    public void Recommend_NothingFitsOutsideTheFleet(int persons)
    {
        Assert.Null(CustomTripBuilderPricing.Recommend(Vehicles, persons));
    }

    // ---------- Totals ----------

    [Fact]
    public void Quote_BhubaneswarPrivateVehicle_SpecExample()
    {
        // 8 travellers, 2 nights / 3 days: 35,000 + 4 rooms × 1,400 × 2 + 8 × 600 × 3 + 8 × 500.
        var q = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, 8, FromBbsr(CustomTripTransport.PrivateVehicle), Advance);

        Assert.Equal("13 Seater AC Traveller", q.Vehicle!.Name);
        Assert.Equal(new BuilderBreakdown(35_000m, 0m, 11_200m, 14_400m, 4_000m, 0m, 4, 2, 3), q.Breakdown);
        Assert.Equal(64_600m, q.PackageTotal);
        Assert.Equal(64_600m, q.TotalAmount);
        Assert.Equal(8_075m, q.PerPersonPrice);
        Assert.Equal(Advance * 8, q.PayNow);
        Assert.Equal(64_600m - Advance * 8, q.Balance);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(16)]
    public void Quote_BhubaneswarByTrain_NeverAddsAVehiclePrice(int persons)
    {
        var q = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, persons, FromBbsr(CustomTripTransport.Train), Advance);

        Assert.Null(q.Vehicle);
        Assert.True(q.TrainIncluded);
        Assert.Equal(0m, q.Breakdown.Vehicle);
        Assert.Equal(3_000m + persons * 700m * 2 + persons * 600m * 3 + persons * 500m, q.PackageTotal);
    }

    [Fact]
    public void Quote_BhubaneswarByTrain_CanAddTheLocalVehicleWhenTheAdminSaysSo()
    {
        var q = CustomTripBuilderPricing.Quote(Koraput with { AddLocalVehicleWithTrain = true }, Vehicles, 1, 5,
            FromBbsr(CustomTripTransport.Train, stay: false, food: false), Advance);

        Assert.Equal("7 Seater", q.Vehicle!.Name);
        Assert.Equal(15_000m, q.Breakdown.Vehicle); // the Koraput price, not Bhubaneswar's 24,000
        Assert.Equal(15_000m + 3_000m + 2_500m, q.PackageTotal);
    }

    [Fact]
    public void Quote_TrainFareCanBePerTraveller()
    {
        var q = CustomTripBuilderPricing.Quote(Koraput with { TrainTicketPerPerson = true }, Vehicles, 1, 4,
            FromBbsr(CustomTripTransport.Train, stay: false, food: false), Advance);

        Assert.Equal(12_000m, q.Breakdown.Train);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(16)]
    public void Quote_BhubaneswarOwnTrainTickets_ChargesNoTrainFareAndNoVehicle(int persons)
    {
        var own = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, persons, FromBbsr(CustomTripTransport.OwnTrain), Advance);
        var booked = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, persons, FromBbsr(CustomTripTransport.Train), Advance);

        Assert.Null(own.Vehicle);
        Assert.False(own.TrainIncluded);
        Assert.Equal(0m, own.Breakdown.Train);
        Assert.Equal(0m, own.Breakdown.Vehicle);
        Assert.Equal(persons * 700m * 2 + persons * 600m * 3 + persons * 500m, own.PackageTotal);
        // Exactly the train fare less than having us book the tickets.
        Assert.Equal(booked.PackageTotal - 3_000m, own.PackageTotal);
    }

    [Fact]
    public void Quote_BhubaneswarOwnTrainTickets_StillGetsTheLocalVehicleWhenTheAdminAddsIt()
    {
        var q = CustomTripBuilderPricing.Quote(Koraput with { AddLocalVehicleWithTrain = true }, Vehicles, 1, 5,
            FromBbsr(CustomTripTransport.OwnTrain, stay: false, food: false), Advance);

        Assert.Equal("7 Seater", q.Vehicle!.Name);
        Assert.Equal(15_000m, q.Breakdown.Vehicle);
        Assert.Equal(0m, q.Breakdown.Train);
        Assert.Equal("Train (own tickets) + local vehicle",
            CustomTripBuilderService.TransportLabel(CustomTripDeparture.Bhubaneswar, CustomTripTransport.OwnTrain, q.TrainIncluded, q.Vehicle is not null));
    }

    [Fact]
    public void Quote_FromKoraput_UsesTheKoraputVehiclePrices()
    {
        // 4 travellers, 1 night, train yes, no stay, no food: 10,000 + 3,000 + 4 × 500.
        var q = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 1, 4, FromKoraput(train: true, stay: false, food: false), Advance);

        Assert.Equal("5 Seater", q.Vehicle!.Name);
        Assert.Equal(15_000m, q.PackageTotal);
        Assert.Equal(3_750m, q.PerPersonPrice);
    }

    [Fact]
    public void Quote_FromKoraput_WithoutTrain_ChargesNoTrain()
    {
        var q = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 3, 13, FromKoraput(train: false), Advance);

        Assert.Equal(new BuilderBreakdown(30_000m, 0m, 13 * 700m * 3, 13 * 600m * 4, 13 * 500m, q.Breakdown.Rounding, 6, 3, 4), q.Breakdown);
    }

    [Fact]
    public void Quote_RoundsThePerPersonPriceUpToTheRupee()
    {
        // 10,000 + 3 × 500 = 11,500 ÷ 3 = 3,833.33 → 3,834 each, 11,502 in all.
        var q = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 1, 3, FromKoraput(train: false, stay: false, food: false), Advance);

        Assert.Equal(11_500m, q.PackageTotal);
        Assert.Equal(3_834m, q.PerPersonPrice);
        Assert.Equal(11_502m, q.TotalAmount);
        Assert.Equal(2m, q.Breakdown.Rounding);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(5, 2)]
    [InlineData(8, 4)]
    [InlineData(13, 6)]
    public void Rooms_OnePerTwoTravellers_OddOneShares(int persons, int rooms)
    {
        Assert.Equal(rooms, CustomTripBuilderPricing.Rooms(persons));
    }

    [Theory]
    // Stay and food are per traveller, never per room: 3 travellers pay for 3 even though they share 1 room.
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(13)]
    public void Quote_StayAndFood_ArePerTraveller_NotPerRoom(int persons)
    {
        var q = CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, persons, FromKoraput(train: false), Advance);

        Assert.Equal(persons * 700m * 2, q.Breakdown.Stay);
        Assert.Equal(persons * 600m * 3, q.Breakdown.Food);
    }

    // ---------- Rejections ----------

    [Fact]
    public void Quote_MoreThanTheBiggestVehicle_AsksToContactTheTeam()
    {
        var ex = Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, 17, FromBbsr(CustomTripTransport.PrivateVehicle), Advance));

        Assert.Contains("more than 16", Assert.Single(ex.Errors));
        Assert.Contains("contact", ex.Errors.First());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Quote_RejectsAnEmptyGroup(int persons)
    {
        Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(Koraput, Vehicles, 2, persons, FromKoraput(false), Advance));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Quote_RejectsALengthThatIsNotOffered(int nights)
    {
        Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(Koraput, Vehicles, nights, 4, FromKoraput(false), Advance));
    }

    [Fact]
    public void Quote_RejectsInconsistentChoices()
    {
        // Bhubaneswar needs train or private vehicle; Koraput has no transport choice.
        Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(Koraput, Vehicles, 1, 4, new BuilderChoice(CustomTripDeparture.Bhubaneswar, null, false, true, true), Advance));
        Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(Koraput, Vehicles, 1, 4, new BuilderChoice(CustomTripDeparture.Destination, CustomTripTransport.PrivateVehicle, false, true, true), Advance));
        Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(Koraput, Vehicles, 1, 4, new BuilderChoice((CustomTripDeparture)9, null, false, true, true), Advance));
    }

    [Fact]
    public void Validate_RejectsDuplicateCapacitiesAndBadAmounts()
    {
        var errors = CustomTripBuilderPricing.Validate(Koraput with { AgencyChargePerPerson = -1m, StayPricePerPersonPerNight = -5m },
            [new("A", 4, null, 1m, 1m), new("B", 4, null, 1m, 1m), new("", 6, null, 0m, 1m)]);

        Assert.Contains(errors, e => e.Contains("different capacity"));
        Assert.Contains(errors, e => e.Contains("Agency charge"));
        Assert.Contains(errors, e => e.Contains("Stay price per person"));
        Assert.Contains(errors, e => e.Contains("needs a name"));
        Assert.Contains(errors, e => e.Contains("Bhubaneswar price"));
        Assert.Empty(CustomTripBuilderPricing.Validate(Koraput, Vehicles));
    }

    // ---------- Real database: admin setup → quote → booking request ----------

    private static BookingService CreateBookingService(GhumoOdishaDbContext db) =>
        new(db, new FakeRazorpayService(), new FakeWhatsAppService(),
            Options.Create(new OrganizerContactOptions { WhatsAppNumber = "919000000000" }),
            NullLogger<BookingService>.Instance);

    private static SaveCustomBuilderRequest DefaultSetup(bool enabled = true) => new(enabled, "Koraput", 1, 3, 1,
        3_000m, false, false, CustomTripBuilderService.Defaults.Vehicles, AllowDestinationStart: true);

    private static async Task<(Trip Trip, Customer Customer)> SeedAsync(GhumoOdishaDbContext db, bool overnight = true, string place = "Koraput")
    {
        // Stay / food / agency are shared by every trip — start each test from the standard ₹1,400 / ₹600 / ₹500.
        await new CustomTripBuilderService(db).SaveRatesAsync(CustomTripBuilderService.Defaults.Rates);
        var now = DateTime.UtcNow;
        var trip = new Trip
        {
            Title = $"{place} Builder {Guid.NewGuid():N}", Description = "Automated test trip.", AmountPerPerson = 1000m,
            Status = TripStatus.Active, CustomDatesOvernightTravel = overnight, CreatedAt = now, UpdatedAt = now
        };
        var customer = new Customer { Name = "Builder Customer", PhoneNumber = TestDb.RandomPhoneNumber(), IsVerified = true, CreatedAt = now, UpdatedAt = now };
        db.Trips.Add(trip);
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return (trip, customer);
    }

    [Fact]
    public async Task Admin_SeesDefaultsUntilSaved_AndCanResaveTheSameVehicles()
    {
        await using var db = TestDb.CreateContext();
        var (trip, _) = await SeedAsync(db);
        var service = new CustomTripBuilderService(db);

        var fresh = await service.GetAdminAsync(trip.TripId);
        Assert.False(fresh.IsSaved);
        Assert.False(fresh.IsEnabled);
        Assert.Equal(4, fresh.Vehicles.Count);
        Assert.Equal(CustomTripBuilderService.Defaults.Rates, fresh.Rates);

        await service.SaveAsync(trip.TripId, DefaultSetup());
        // Saving again replaces the vehicles with the same capacities (unique per trip) — must not clash.
        var saved = await service.SaveAsync(trip.TripId, DefaultSetup() with { TrainTicketPrice = 3_200m });

        Assert.True(saved.IsSaved);
        Assert.True(saved.IsEnabled);
        Assert.Equal(3_200m, saved.TrainTicketPrice);
        Assert.Equal([4, 6, 12, 16], saved.Vehicles.Select(v => v.MaxPassengers));
    }

    [Fact]
    public async Task StayAndFood_AreOneRateForEveryTrip()
    {
        await using var db = TestDb.CreateContext();
        var (koraput, _) = await SeedAsync(db, place: "Koraput");
        var (puri, _) = await SeedAsync(db, place: "Puri");
        var service = new CustomTripBuilderService(db);
        await service.SaveAsync(koraput.TripId, DefaultSetup());
        await service.SaveAsync(puri.TripId, DefaultSetup() with { DestinationName = "Puri", AllowDestinationStart = false });
        var request = new CustomTripQuoteRequest(2, 8, new CustomTripChoiceDto(CustomTripDeparture.Bhubaneswar, CustomTripTransport.PrivateVehicle, false, true, true));

        try
        {
            await Assert.ThrowsAsync<ValidationAppException>(() => service.SaveRatesAsync(new CustomTripRatesDto(-1m, 700m, 600m)));

            // ₹800 / person / night and ₹700 / person / day: both trips change, no per-trip edit needed.
            await service.SaveRatesAsync(new CustomTripRatesDto(500m, 800m, 700m));
            var expected = 35_000m + 8 * 800m * 2 + 8 * 700m * 3 + 8 * 500m;
            Assert.Equal(expected, (await service.QuoteAsync(koraput.TripId, request)).TotalAmount);
            Assert.Equal(expected, (await service.QuoteAsync(puri.TripId, request)).TotalAmount);
            Assert.Equal(800m, (await service.GetAdminAsync(puri.TripId)).Rates.StayPricePerPersonPerNight);
        }
        finally
        {
            await service.SaveRatesAsync(CustomTripBuilderService.Defaults.Rates);
        }
    }

    [Fact]
    public async Task TripPage_OffersTheBuilderInsteadOfBands_OnlyWhenSwitchedOn()
    {
        await using var db = TestDb.CreateContext();
        var (trip, _) = await SeedAsync(db);
        var builder = new CustomTripBuilderService(db);
        var customDates = new CustomDateService(db, Options.Create(new CustomBookingOptions()));

        await builder.SaveAsync(trip.TripId, DefaultSetup(enabled: false));
        Assert.Null((await customDates.GetOptionsAsync(trip.TripId)).Builder);
        await Assert.ThrowsAsync<ValidationAppException>(() =>
            builder.QuoteAsync(trip.TripId, new CustomTripQuoteRequest(1, 4, new CustomTripChoiceDto(CustomTripDeparture.Destination, null, false, false, false))));

        await builder.SaveAsync(trip.TripId, DefaultSetup());
        var options = await customDates.GetOptionsAsync(trip.TripId);
        Assert.NotNull(options.Builder);
        Assert.Equal(16, options.Builder.MaxPersons);
        Assert.Equal([1, 2, 3], options.Durations.Select(d => d.Nights));
        Assert.Equal(["Swift", "Dzire", "Hyundai Exter"], options.Builder.Vehicles[0].Examples);

        var quote = await builder.QuoteAsync(trip.TripId,
            new CustomTripQuoteRequest(2, 8, new CustomTripChoiceDto(CustomTripDeparture.Bhubaneswar, CustomTripTransport.PrivateVehicle, false, true, true)));
        Assert.Equal(64_600m, quote.TotalAmount);
        Assert.Equal("13 Seater AC Traveller", quote.Vehicle!.Name);
    }

    [Fact]
    public async Task Request_IsPricedOnTheServer_AndOnlyTheAdminSeesTheBreakdown()
    {
        await using var db = TestDb.CreateContext();
        var (trip, customer) = await SeedAsync(db, overnight: true);
        await new CustomTripBuilderService(db).SaveAsync(trip.TripId, DefaultSetup());
        var bookings = CreateBookingService(db);
        var start = TripCalendar.Today().AddDays(10);

        // Without the choices the request is refused — there's nothing to price.
        await Assert.ThrowsAsync<ValidationAppException>(() => bookings.RequestCustomBookingAsync(customer.CustomerId,
            new CreateCustomBookingRequest(trip.TripId, 2, start, 5, 3, null, true)));

        var result = await bookings.RequestCustomBookingAsync(customer.CustomerId, new CreateCustomBookingRequest(
            trip.TripId, 2, start, 5, 3, null, true,
            Package: new CustomTripChoiceDto(CustomTripDeparture.Bhubaneswar, CustomTripTransport.PrivateVehicle, false, true, true)));

        var b = result.Booking;
        Assert.True(b.IsCustom);
        Assert.Equal(BookingStatus.AwaitingPayment, b.BookingStatus);
        Assert.Equal(64_600m, b.TotalAmount);
        Assert.Equal(8_075m, b.AmountPerPerson);
        Assert.Equal(4, b.RoomsAllotted);
        Assert.Equal(start.AddDays(4), b.EndDate); // overnight from Bhubaneswar
        var package = b.Custom!.Package!;
        Assert.Equal("Bhubaneswar", package.DeparturePlace);
        Assert.Equal("13 Seater AC Traveller", package.VehicleName);
        Assert.True(package.StayIncluded && package.FoodIncluded && !package.TrainIncluded);

        // The customer's timeline has the total, never the parts.
        var customerView = await bookings.GetCustomerBookingDetailAsync(customer.CustomerId, b.BookingId);
        Assert.DoesNotContain(customerView.Timeline, e => e.Title.Contains("breakdown", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(customerView.Timeline, e => (e.Description ?? "").Contains("Agency"));

        var admin = await bookings.GetAdminBookingDetailAsync(b.BookingId);
        Assert.Equal(new CustomPackageBreakdownDto(35_000m, 0m, 11_200m, 14_400m, 4_000m, 0m, 4, 2, 3), admin.CustomBreakdown);
    }

    [Fact]
    public async Task Request_FromKoraput_HasNoRoadNights_AndNoBhubaneswarPickup()
    {
        await using var db = TestDb.CreateContext();
        var (trip, customer) = await SeedAsync(db, overnight: true);
        var pickup = new PickupPoint { TripId = trip.TripId, Location = "Bhubaneswar Station", Time = "8 PM", CreatedAt = DateTime.UtcNow };
        db.PickupPoints.Add(pickup);
        await db.SaveChangesAsync();
        await new CustomTripBuilderService(db).SaveAsync(trip.TripId, DefaultSetup());
        var start = TripCalendar.Today().AddDays(10);

        var result = await CreateBookingService(db).RequestCustomBookingAsync(customer.CustomerId, new CreateCustomBookingRequest(
            trip.TripId, 1, start, 2, 2, pickup.PickupPointId, true,
            Package: new CustomTripChoiceDto(CustomTripDeparture.Destination, null, true, false, false)));

        Assert.Equal(start.AddDays(1), result.Booking.EndDate);
        Assert.Null(result.Booking.PickupPointLocation);
        Assert.Equal(15_000m, result.Booking.TotalAmount);
        Assert.Equal("Koraput", result.Booking.Custom!.Package!.DeparturePlace);
        Assert.Equal("Local vehicle + train tickets", result.Booking.Custom.Package.TransportLabel);
    }

    // ---------- Every trip except Koraput: Bhubaneswar only ----------

    [Fact]
    public void Quote_BhubaneswarOnlyTrip_RefusesADestinationStart()
    {
        var puri = Koraput with { DestinationName = "Puri", AllowDestinationStart = false };

        var ex = Assert.Throws<ValidationAppException>(() =>
            CustomTripBuilderPricing.Quote(puri, Vehicles, 1, 4, FromKoraput(train: false), Advance));
        Assert.Contains("starts from Bhubaneswar", ex.Errors.First());

        // Vehicle + stay + food pricing still works from Bhubaneswar.
        Assert.Equal(64_600m, CustomTripBuilderPricing.Quote(puri, Vehicles, 2, 8, FromBbsr(CustomTripTransport.PrivateVehicle), Advance).TotalAmount);
    }

    [Fact]
    public void Validate_BhubaneswarOnlyTrip_NeedsNoDestinationPrices()
    {
        var puri = Koraput with { DestinationName = "Puri", AllowDestinationStart = false };
        BuilderVehicle[] bbsrOnly = [new("5 Seater", 4, null, 9_000m, 0m), new("7 Seater", 6, null, 12_000m, 0m)];

        Assert.Empty(CustomTripBuilderPricing.Validate(puri, bbsrOnly));
        // …unless Bhubaneswar-by-train is set to add the local vehicle, which uses that price.
        Assert.NotEmpty(CustomTripBuilderPricing.Validate(puri with { AddLocalVehicleWithTrain = true }, bbsrOnly));
        Assert.NotEmpty(CustomTripBuilderPricing.Validate(Koraput, bbsrOnly));
    }

    [Fact]
    public async Task Defaults_OfferTheDestinationStartOnlyForKoraput()
    {
        await using var db = TestDb.CreateContext();
        var (koraput, _) = await SeedAsync(db, place: "Koraput");
        var (puri, customer) = await SeedAsync(db, place: "Puri");
        var service = new CustomTripBuilderService(db);

        Assert.True((await service.GetAdminAsync(koraput.TripId)).AllowDestinationStart);
        var puriDefaults = await service.GetAdminAsync(puri.TripId);
        Assert.False(puriDefaults.AllowDestinationStart);

        await service.SaveAsync(puri.TripId, DefaultSetup() with { DestinationName = "Puri", AllowDestinationStart = false });
        var options = await new CustomDateService(db, Options.Create(new CustomBookingOptions())).GetOptionsAsync(puri.TripId);
        Assert.False(options.Builder!.AllowDestinationStart);

        await Assert.ThrowsAsync<ValidationAppException>(() => CreateBookingService(db).RequestCustomBookingAsync(customer.CustomerId,
            new CreateCustomBookingRequest(puri.TripId, 1, TripCalendar.Today().AddDays(10), 2, 2, null, true,
                Package: new CustomTripChoiceDto(CustomTripDeparture.Destination, null, false, true, true))));
    }
}
