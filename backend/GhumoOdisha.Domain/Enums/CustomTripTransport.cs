namespace GhumoOdisha.Domain.Enums;

/// <summary>How a trip-builder group gets there from Bhubaneswar (persisted as int).</summary>
public enum CustomTripTransport
{
    /// <summary>Train tickets — no Bhubaneswar vehicle package is charged.</summary>
    Train = 1,

    /// <summary>A private vehicle from Bhubaneswar, chosen by group size.</summary>
    PrivateVehicle = 2,

    /// <summary>By train, but the group books its own tickets — no train fare and no Bhubaneswar vehicle package.</summary>
    OwnTrain = 3,
}
