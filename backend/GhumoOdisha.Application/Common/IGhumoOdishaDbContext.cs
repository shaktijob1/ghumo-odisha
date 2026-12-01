using GhumoOdisha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace GhumoOdisha.Application.Common;

public interface IGhumoOdishaDbContext
{
    DatabaseFacade Database { get; }

    DbSet<Trip> Trips { get; }
    DbSet<TripPhoto> TripPhotos { get; }
    DbSet<TripHighlight> TripHighlights { get; }
    DbSet<RoomPhoto> RoomPhotos { get; }
    DbSet<VehiclePhoto> VehiclePhotos { get; }
    DbSet<PickupPoint> PickupPoints { get; }
    DbSet<OrganizerPhoto> OrganizerPhotos { get; }
    DbSet<HolidayDestination> HolidayDestinations { get; }
    DbSet<HolidayPackage> HolidayPackages { get; }
    DbSet<BookingPaymentOrder> BookingPaymentOrders { get; }
    DbSet<PaymentQrCode> PaymentQrCodes { get; }
    DbSet<SiteHeroPhoto> SiteHeroPhotos { get; }
    DbSet<TermsAcceptance> TermsAcceptances { get; }
    DbSet<ItineraryDay> ItineraryDays { get; }
    DbSet<ItineraryPoint> ItineraryPoints { get; }
    DbSet<TripDateSlot> TripDateSlots { get; }
    DbSet<TripCustomDuration> TripCustomDurations { get; }
    DbSet<TripCustomPriceBand> TripCustomPriceBands { get; }
    DbSet<TripCustomBuilder> TripCustomBuilders { get; }
    DbSet<TripCustomVehicle> TripCustomVehicles { get; }
    DbSet<CustomTripRates> CustomTripRates { get; }
    DbSet<PushSubscription> PushSubscriptions { get; }
    DbSet<PushNotification> PushNotifications { get; }
    DbSet<Booking> Bookings { get; }
    DbSet<BookingPayment> BookingPayments { get; }
    DbSet<BookingTraveller> BookingTravellers { get; }
    DbSet<BookingEvent> BookingEvents { get; }
    DbSet<Customer> Customers { get; }
    DbSet<AdminUser> AdminUsers { get; }
    DbSet<CustomerOtp> CustomerOtps { get; }
    DbSet<BookingRefund> BookingRefunds { get; }
    DbSet<CustomerRefreshToken> CustomerRefreshTokens { get; }
    DbSet<CouponCode> CouponCodes { get; }
    DbSet<CouponRedemption> CouponRedemptions { get; }
    DbSet<CouponPayout> CouponPayouts { get; }
    DbSet<AppLog> AppLogs { get; }
    DbSet<AdminActivity> AdminActivities { get; }
    DbSet<SearchLog> SearchLogs { get; }
    DbSet<Destination> Destinations { get; }
    DbSet<TravelMoment> TravelMoments { get; }
    DbSet<BlogPost> BlogPosts { get; }
    DbSet<BlogPostPhoto> BlogPostPhotos { get; }
    DbSet<Driver> Drivers { get; }
    DbSet<DriverRefreshToken> DriverRefreshTokens { get; }
    DbSet<DriverDocument> DriverDocuments { get; }
    DbSet<Car> Cars { get; }
    DbSet<CarPhoto> CarPhotos { get; }
    DbSet<CarPricing> CarPricings { get; }
    DbSet<CarPricingTier> CarPricingTiers { get; }
    DbSet<CarBooking> CarBookings { get; }
    DbSet<CarTripExecution> CarTripExecutions { get; }
    DbSet<CarAuditEvent> CarAuditEvents { get; }
    DbSet<ServiceArea> ServiceAreas { get; }
    DbSet<CustomerTripInterest> CustomerTripInterests { get; }
    DbSet<CrmFollowUp> CrmFollowUps { get; }
    DbSet<CrmWhatsAppTemplate> CrmWhatsAppTemplates { get; }
    DbSet<CrmCommunication> CrmCommunications { get; }
    DbSet<CrmNote> CrmNotes { get; }
    DbSet<CrmStatusChange> CrmStatusChanges { get; }

    Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
