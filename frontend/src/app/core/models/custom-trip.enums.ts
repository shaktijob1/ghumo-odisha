// "Customize your trip" enums — kept apart from custom-dates.model (which the initial bundle reaches)
// so their runtime code only ships with the lazy trip page.

export enum CustomTripDeparture {
  Bhubaneswar = 1,
  /** At the destination itself (e.g. Koraput) — the local vehicle is always included. */
  Destination = 2,
}

export enum CustomTripTransport {
  /** Train tickets — no Bhubaneswar vehicle package is charged. */
  Train = 1,
  PrivateVehicle = 2,
  /** By train, tickets booked by the group itself — no train fare, no Bhubaneswar vehicle. */
  OwnTrain = 3,
}
