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
}
