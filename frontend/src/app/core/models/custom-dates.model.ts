import type { CustomTripDeparture, CustomTripTransport } from './custom-trip.enums';

/** "Choose your own dates" — mirrors GhumoOdisha.Application.CustomDates DTOs. */

export interface CustomPriceBand {
  minPersons: number;
  maxPersons: number;
  /** TOTAL package price for a group in this band, split equally between its travellers. */
  totalPrice: number;
}

export interface CustomDuration {
  nights: number;
  days: number;
  /** "2 Nights / 3 Days" */
  label: string;
  minPersons: number;
  maxPersons: number;
  bands: CustomPriceBand[];
}

/** Trip page: what the option offers (no durations = option hidden). Display only — the API prices every booking. */
export interface CustomDateOptions {
  minLeadDays: number;
  earliestStartDate: string;
  latestStartDate: string;
  advancePerPerson: number;
  durations: CustomDuration[];
  /** The start date is the night the group leaves Bhubaneswar; back the morning after the last trip day. */
  overnightTravel: boolean;
  /** Set when the trip is priced with "Customize your trip" (the durations then carry no bands). */
  builder?: CustomBuilderOptions | null;
}

export interface AdminCustomPricing {
  supportedNights: number[];
  durations: CustomDuration[];
  warnings: string[];
  overnightTravel: boolean;
}

export interface SaveCustomPricingRequest {
  durations: { nights: number; bands: CustomPriceBand[] }[];
  /** First and last nights are travel nights (not counted): 1 night from the 10th runs 10 → 13. */
  overnightTravel: boolean;
}

/** Only the choices — never a price; the API looks the price up from the stored bands. */
export interface CreateCustomBookingRequest {
  tripId: number;
  nights: number;
  startDate: string;
  maleCount: number;
  femaleCount: number;
  pickupPointId: number | null;
  agreedToTerms: boolean;
  clientRequestId?: string | null;
  customerNotes?: string | null;
  /** Required when the trip uses "Customize your trip": the group's choices (never a price). */
  package?: CustomTripChoice | null;
}

/** A custom booking's length and package price breakdown. */
export interface CustomBookingDetails {
  nights: number;
  days: number;
  durationLabel: string;
  packageTotal: number;
  bandMinPersons: number;
  bandMaxPersons: number;
  overnightTravel?: boolean;
  /** "Customize your trip" bookings: what the group chose. */
  package?: CustomPackageChoices | null;
}

// ---------- "Customize your trip" (vehicle / train / stay / food) — mirrors CustomTripBuilderDtos ----------
// The enums live in custom-trip.enums.ts.

/** A vehicle category as the customer sees it — never a price. */
export interface CustomBuilderVehicle {
  name: string;
  maxPassengers: number;
  examples: string[];
}

export interface CustomBuilderOptions {
  /** "Koraput" */
  destinationName: string;
  minPersons: number;
  /** Biggest vehicle's capacity (16) — larger groups are asked to contact the team. */
  maxPersons: number;
  vehicles: CustomBuilderVehicle[];
  /** False = every group starts from Bhubaneswar (Koraput is the only trip where people join directly). */
  allowDestinationStart: boolean;
}

/** Only the group's choices travel to the API — never a price. */
export interface CustomTripChoice {
  departure: CustomTripDeparture;
  /** Bhubaneswar only. */
  transport: CustomTripTransport | null;
  /** Destination start only: are train tickets needed? */
  includeTrain: boolean;
  includeStay: boolean;
  includeFood: boolean;
}

export interface CustomTripQuoteRequest {
  nights: number;
  persons: number;
  choice: CustomTripChoice;
}

/** Live price — the total only, worked out by the API from the stored rates. */
export interface CustomTripQuote {
  persons: number;
  nights: number;
  days: number;
  durationLabel: string;
  perPersonPrice: number;
  totalAmount: number;
  payNow: number;
  balance: number;
  vehicle: CustomBuilderVehicle | null;
  rooms: number;
}

/** What a customized booking includes (no amounts). */
export interface CustomPackageChoices {
  departure: CustomTripDeparture;
  departurePlace: string;
  transport: CustomTripTransport | null;
  /** "Train", "Private vehicle", "Local vehicle + train tickets"… */
  transportLabel: string;
  vehicleName: string | null;
  trainIncluded: boolean;
  stayIncluded: boolean;
  foodIncluded: boolean;
}

/** Admin only: where a customized booking's money goes. */
export interface CustomPackageBreakdown {
  vehicle: number;
  train: number;
  stay: number;
  food: number;
  agency: number;
  rounding: number;
  rooms: number;
  nights: number;
  days: number;
}

export interface AdminCustomVehicle {
  name: string;
  maxPassengers: number;
  examples: string | null;
  priceFromBhubaneswar: number;
  priceFromDestination: number;
}

export interface CustomBuilderSettings {
  isEnabled: boolean;
  destinationName: string;
  /** Groups may also start at the destination (Koraput). Off = Bhubaneswar only. */
  allowDestinationStart: boolean;
  minNights: number;
  maxNights: number;
  minPersons: number;
  trainTicketPrice: number;
  trainTicketPerPerson: boolean;
  addLocalVehicleWithTrain: boolean;
  vehicles: AdminCustomVehicle[];
}

/** Stay, food and the agency charge — one set shared by every trip. */
export interface CustomTripRates {
  agencyChargePerPerson: number;
  /** Per traveller per night (stay and food are both per person, never per room). */
  stayPricePerPersonPerNight: number;
  foodPricePerPersonPerDay: number;
}

export interface AdminCustomBuilder extends CustomBuilderSettings {
  /** False = not set up yet; the fields hold the suggested defaults. */
  isSaved: boolean;
  /** The shared stay / food / agency rates this trip uses. */
  rates: CustomTripRates;
  supportedNights: number[];
}
