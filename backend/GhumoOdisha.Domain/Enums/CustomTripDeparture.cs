namespace GhumoOdisha.Domain.Enums;

/// <summary>Where a trip-builder group starts from (persisted as int).</summary>
public enum CustomTripDeparture
{
    /// <summary>From Bhubaneswar — by train, or in a private vehicle priced from Bhubaneswar.</summary>
    Bhubaneswar = 1,

    /// <summary>At the destination itself (e.g. Koraput) — the local vehicle is always included.</summary>
    Destination = 2,
}
