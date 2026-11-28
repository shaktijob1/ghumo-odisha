import { TripBookingState, TripDateSlotStatus, TripStatus } from './enums.model';

/** One question and answer, shown on the page and in its FAQPage structured data. */
export interface FaqItem {
  question: string;
  answer: string;
}

export interface TripDestinationLink {
  name: string;
  slug: string;
}

export interface TripInclusions {
  breakfast: boolean;
  lunch: boolean;
  dinner: boolean;
  stay: boolean;
  coordinator: boolean;
  acVehicle: boolean;
  pushbackVehicle: boolean;
  camping: boolean;
  bonfire: boolean;
  musicalNight: boolean;
  swimmingPool: boolean;
}

/** One chip on the "About this trip" card — an icon key (see ABOUT_ICONS) and a label. */
export interface TripAboutTag {
  icon: string;
  label: string;
}

/** The admin's "About this trip" card. Empty tags = chips built from the inclusions. */
export interface TripAbout {
  tagline: string | null;
  tags: TripAboutTag[];
  perfectFor: TripAboutTag[];
  safetyTitle: string | null;
  safetyText: string | null;
  closingLine: string | null;
  showCoordinators: boolean;
}

export interface TripPhoto {
  tripPhotoId: number;
  imageUrl: string;
  displayOrder: number;
}

export interface RoomPhoto {
  roomPhotoId: number;
  imageUrl: string;
  displayOrder: number;
}

export interface VehiclePhoto {
  vehiclePhotoId: number;
  imageUrl: string;
  displayOrder: number;
}

export interface PickupPoint {
  pickupPointId: number;
  location: string;
  time: string;
  displayOrder: number;
}

export interface TripHighlight {
  tripHighlightId: number;
  placeName: string;
  description: string;
  photoUrl: string;
  displayOrder: number;
}

export interface ItineraryPoint {
  itineraryPointId: number;
  time: string;
  description: string;
  displayOrder: number;
}

export interface ItineraryDay {
  itineraryDayId: number;
  dayNumber: number;
  title: string;
  description: string;
  displayOrder: number;
  points: ItineraryPoint[];
  /** Null = the main itinerary; 1, 2, 3… = the "N Nights / N+1 Days" itinerary this day belongs to. */
  nights?: number | null;
}

export interface DateSlot {
  tripDateSlotId: number;
  startDate: string;
  endDate: string;
  totalSeats: number;
  availableSeats: number;
  isSoldOut: boolean;
  /** Gents / ladies already booked on this date — shown instead of seats left. */
  gentsBooked: number;
  ladiesBooked: number;
  /** Places still open for gents / ladies — no gender cap, so both equal the seats still free. */
  gentsLeft: number;
  ladiesLeft: number;
  /** Online booking has closed (6 AM India time on the trip day, or the trip is marked Closed) — customers see "Seats filled". */
  isBookingClosed: boolean;
  status: TripDateSlotStatus;
  /** Per-person price for a booking made today (the departure's price, or its early-booking price) — what checkout charges. */
  pricePerPerson: number;
  /** The departure's normal price (struck through while the early-booking price applies). */
  regularPrice: number;
  /** Last day of the early-booking price, or null when it doesn't apply today. */
  earlyBirdEndsOn: string | null;
  /** This departure's own price set by the admin; null = the trip's price. */
  slotPrice?: number | null;
  /** Leaves Bhubaneswar on the night of startDate, back the morning of endDate — the road nights aren't trip nights. */
  overnightTravel?: boolean;
}

export interface TripSummary {
  tripId: number;
  title: string;
  amountPerPerson: number;
  coverImageUrl: string | null;
  durationLabel: string | null;
  nextSlotStartDate: string | null;
  nextSlotEndDate: string | null;
  nextSlotAvailableSeats: number | null;
  nextSlotTotalSeats: number | null;
  inclusions: TripInclusions;
  highlightPlaceNames: string[];
  photos: TripPhoto[];
  destinationNames: string[];
  /** Display-only: upcoming active departures for the card's rolling dates strip. */
  upcomingSlots: UpcomingSlot[];
  /** Bookable departures not already in upcomingSlots — offered when every date on the card is booked. */
  nextOpenSlots?: UpcomingSlot[];
  /** Lowest per-person price bookable today across open departures — the "From ₹…" price. */
  fromPrice: number;
  /** Open, or marked Booked / Closed by the admin. */
  bookingState: TripBookingState;
  /** Category keys ("PoolParty", "Beach"…) — see TRIP_CATEGORIES. */
  categories: string[];
  /** The admin's own days / nights (null = counted from the dates). */
  durationDays?: number | null;
  durationNights?: number | null;
}

export interface TripDetail {
  tripId: number;
  title: string;
  description: string;
  amountPerPerson: number;
  inclusions: TripInclusions;
  photos: TripPhoto[];
  highlights: TripHighlight[];
  itineraryDays: ItineraryDay[];
  roomPhotos: RoomPhoto[];
  vehiclePhotos: VehiclePhoto[];
  pickupPoints: PickupPoint[];
  dateSlots: DateSlot[];
  itineraryPdfUrl: string | null;
  /** Destination pages this trip covers. */
  destinations: TripDestinationLink[];
  /** City the trip leaves from, when its itinerary names it (e.g. Bhubaneswar). */
  departureCity: string | null;
  /** "4 Days / 3 Nights", from the next departure. */
  durationLabel: string | null;
  /** Every place the trip visits, as entered by the admin. */
  placesCovered: string[];
  /** "Good to know" questions built by the API from this trip and the booking rules. */
  faqs: FaqItem[];
  /** Lowest per-person price bookable today across open departures — the "From ₹…" price. */
  fromPrice: number;
  /** Open, or marked Booked / Closed by the admin. */
  bookingState: TripBookingState;
  /** Category keys ("PoolParty", "Beach"…) — see TRIP_CATEGORIES. */
  categories: string[];
  /** The admin's own days / nights (null = counted from the dates). */
  durationDays?: number | null;
  durationNights?: number | null;
  about?: TripAbout | null;
}

export interface AdminTripListItem {
  tripId: number;
  title: string;
  amountPerPerson: number;
  status: TripStatus;
  dateSlotCount: number;
  nextSlotStartDate: string | null;
  nextSlotTotalSeats: number | null;
  nextSlotAvailableSeats: number | null;
  confirmedBookingCount: number;
  bookingState: TripBookingState;
  categories: string[];
}

export interface AdminTripDetail {
  tripId: number;
  title: string;
  description: string;
  amountPerPerson: number;
  inclusions: TripInclusions;
  status: TripStatus;
  createdAt: string;
  updatedAt: string;
  photos: TripPhoto[];
  highlights: TripHighlight[];
  itineraryDays: ItineraryDay[];
  roomPhotos: RoomPhoto[];
  vehiclePhotos: VehiclePhoto[];
  pickupPoints: PickupPoint[];
  dateSlots: DateSlot[];
  destinationIds: number[];
  destinationNames: string[];
  itineraryPdfUrl: string | null;
  allowCoupons: boolean;
  placesCovered: string[];
  bookingState: TripBookingState;
  categories: string[];
  durationDays?: number | null;
  durationNights?: number | null;
  about?: TripAbout | null;
}

export interface CreateTripRequest {
  title: string;
  description: string;
  amountPerPerson: number;
  includesBreakfast: boolean;
  includesLunch: boolean;
  includesDinner: boolean;
  includesStay: boolean;
  includesCoordinator: boolean;
  includesAcVehicle: boolean;
  includesPushbackVehicle: boolean;
  includesCamping: boolean;
  includesBonfire: boolean;
  includesMusicalNight: boolean;
  includesSwimmingPool: boolean;
  allowCoupons: boolean;
  destinationIds?: number[];
  /** Every place the trip visits — shown on the trip page and matched by the site search. */
  placesCovered?: string[];
  /** Category keys ("PoolParty", "Beach"…) for the home page filter. */
  categories?: string[];
  durationDays?: number | null;
  durationNights?: number | null;
}

export interface UpdateTripRequest extends CreateTripRequest {
  status: TripStatus;
}

export interface AddDateSlotRequest {
  startDate: string;
  endDate: string;
  totalSeats: number;
  /** This date's own price; null = the trip's price. */
  pricePerPerson?: number | null;
  /** Leaves on the night of startDate, back the morning of endDate (10 → 13 = 1 Night / 2 Days). */
  overnightTravel?: boolean;
}

export interface UpdateDateSlotRequest extends AddDateSlotRequest {
  status: TripDateSlotStatus;
}

export interface AddItineraryDayRequest {
  dayNumber: number;
  title: string;
  description: string;
  /** Null = the main itinerary; 1, 2, 3… = that length's itinerary. */
  nights?: number | null;
}

export interface UpdateItineraryDayRequest extends AddItineraryDayRequest {
  displayOrder: number;
}

export interface AddItineraryPointRequest {
  time: string;
  description: string;
}

export interface UpdateItineraryPointRequest extends AddItineraryPointRequest {
  displayOrder: number;
}

export interface AddPickupPointRequest {
  location: string;
  time: string;
}

export interface UpdatePickupPointRequest extends AddPickupPointRequest {
  displayOrder: number;
}

export interface UpcomingSlot {
  startDate: string;
  availableSeats: number;
}

/** A home page filter chip: category key and how many bookable trips it has. */
export interface TripCategoryCount {
  category: string;
  tripCount: number;
}
