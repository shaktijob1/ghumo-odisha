import { CommonModule } from '@angular/common';
import { BookingStatus, TripBookingState } from '../../core/models/enums.model';
import { LoginModalService } from '../../core/services/login-modal.service';
import { Component, ElementRef, HostListener, OnDestroy, OnInit, computed, effect, inject, signal, untracked, viewChild, viewChildren } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Location } from '@angular/common';
import { parseTripId, tripPath } from '../../shared/utils/trip-path';
import { PublicTripService } from '../../core/services/public-trip.service';
import { CustomTripQuoteService } from '../../core/services/custom-trip-quote.service';
import { CustomerBookingService } from '../../core/services/customer-booking.service';
import { CustomerAuthService } from '../../core/services/customer-auth.service';
import { CustomerProfileService } from '../../core/services/customer-profile.service';
import { ContactService } from '../../core/services/contact.service';
import { ToastService } from '../../core/services/toast.service';
import { TermsDialogService } from '../../core/services/terms-dialog.service';
import { TripDetail, DateSlot, ItineraryDay, TripHighlight, TripInclusions, TripSummary } from '../../core/models/trip.model';
import { TripWhatsAppService } from '../../core/services/trip-whatsapp.service';
import { BookingResponse, CreateBookingResult } from '../../core/models/booking.model';
import { CustomerAuthResponse } from '../../core/models/auth.model';
import { StatePanelComponent } from '../../shared/components/state-panel.component';
import { SeatSelectorComponent } from '../../shared/components/seat-selector.component';
import { WhatsappAuthComponent } from '../../shared/components/whatsapp-auth.component';
import { PaymentPanelComponent } from '../../shared/components/payment-panel.component';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { BreadcrumbsComponent, Crumb } from '../../shared/components/breadcrumbs.component';
import { FaqListComponent } from '../../shared/components/faq-list.component';
import { downloadFile } from '../../shared/utils/download-file';
import { toLocalDateKey } from '../../shared/utils/date-key';
import { payNowFor } from '../../shared/components/booking-price-summary.component';
import { CouponSelection } from '../../shared/components/coupon-field.component';
import { roomsForSeats } from '../../shared/utils/rooms';
import { scrollRowBy } from '../../shared/utils/scroll-row';
import { TripAboutCardComponent } from './trip-about-card.component';
import { DatePickerComponent } from '../../shared/components/date-picker.component';
import { CustomDateOptions, CustomTripQuote, CustomTripQuoteRequest } from '../../core/models/custom-dates.model';
import { CustomTripDeparture, CustomTripTransport } from '../../core/models/custom-trip.enums';
import { addNights, customQuote } from '../../shared/utils/custom-pricing';
import { CustomTripPlanComponent, TripPlan, emptyTripPlan, tripPlanChoice } from './custom-trip-plan.component';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';

type PhotoRow = 'hl' | 'stay' | 'travel' | 'more';

// Booking popup: confirm date → confirm seats (rooms shown) → then the 'flow' chain of
// pickup point / sign-in / name / create request → trip summary with coupon + Pay Now.
// "Customize your trip" adds 'plan' (departure, transport, stay, food) and 'review' (the final price).
type BookingStep = 'date' | 'seats' | 'plan' | 'review' | 'flow';

/** What a booking request is made from — compared to reuse a set-aside draft instead of creating another. */
type BookingParams = { key: string; seats: number; gents: number; pickupId: number | null };

type LoadState = 'loading' | 'ready' | 'error' | 'not-found';

type InclusionKey = keyof TripInclusions;


const MONTH_NAMES = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

@Component({
  selector: 'app-trip-detail',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, StatePanelComponent, SeatSelectorComponent, WhatsappAuthComponent, PaymentPanelComponent, ImageUrlPipe, BreadcrumbsComponent, FaqListComponent, TripAboutCardComponent, DatePickerComponent, CustomTripPlanComponent],
  templateUrl: './trip-detail.component.html',
  styleUrls: ['./trip-detail.component.css', './trip-detail-sections.component.css'],
})
export class TripDetailComponent implements OnInit, OnDestroy {
  readonly TripBookingState = TripBookingState;
  readonly CustomTripDeparture = CustomTripDeparture;
  readonly CustomTripTransport = CustomTripTransport;
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly tripService = inject(PublicTripService);
  private readonly quoteService = inject(CustomTripQuoteService);
  private readonly bookingService = inject(CustomerBookingService);
  readonly auth = inject(CustomerAuthService);
  readonly contactService = inject(ContactService);
  private readonly profileService = inject(CustomerProfileService);
  private readonly toast = inject(ToastService);
  readonly termsDialog = inject(TermsDialogService);
  private readonly loginModal = inject(LoginModalService);

  readonly contact = this.contactService.get();

  // Wider than phones: the photo gallery (with the trip name over it) shows instead of the single
  // hero, so exactly one of the two carries the page's <h1>. Same 641px breakpoint as styles.css.
  private readonly wideQuery = typeof window !== 'undefined' ? window.matchMedia('(min-width: 641px)') : null;
  readonly wide = signal(this.wideQuery?.matches ?? true);
  private readonly onWideChange = (e: MediaQueryListEvent) => this.wide.set(e.matches);

  /** Home › (first destination) › this trip — same trail as the API's BreadcrumbList. */
  readonly crumbs = computed<Crumb[]>(() => {
    const t = this.trip();
    if (!t) return [];
    const items: Crumb[] = [];
    const main = t.destinations[0];
    if (main) items.push({ label: main.name, link: '/destinations/' + main.slug });
    items.push({ label: t.title });
    return items;
  });

  /** Other trips, those sharing a destination with this one first (same rule as the server-rendered page). */
  readonly relatedTrips = signal<TripSummary[]>([]);
  readonly tripPath = tripPath;
  readonly state = signal<LoadState>('loading');
  readonly trip = signal<TripDetail | null>(null);

  readonly heroIndex = signal(0);
  readonly selectedSlotId = signal<number | null>(null);
  /** Travellers are chosen as gents + ladies ; seats are their total. */
  readonly gents = signal(1);
  readonly ladies = signal(0);
  readonly seats = computed(() => this.gents() + this.ladies());
  // Chosen in the sidebar; carried into the payment step, where it is (re)validated for this customer.
  readonly coupon = signal<CouponSelection | null>(null);
  // A coupon's amount is per seat (₹200 × 4 seats = ₹800 off) — same as BookingPaymentService server-side.
  readonly couponDiscount = computed(() => (this.coupon()?.validated ? this.coupon()!.discountAmount * this.seats() : 0));
  readonly submitting = signal(false);
  readonly submitError = signal<string | null>(null);
  readonly bookingResult = signal<CreateBookingResult | null>(null);
  readonly showAuthModal = signal(false);

  readonly paymentConfirmed = signal(false);
  readonly confirmedBooking = signal<BookingResponse | null>(null);
  readonly downloadingInvoice = signal(false);

  readonly selectedPickupPointId = signal<number | null>(null);

  readonly showNamePrompt = signal(false);
  readonly namePromptValue = signal('');
  readonly namePromptSubmitting = signal(false);
  readonly namePromptError = signal<string | null>(null);

  readonly selectedHighlight = signal<TripHighlight | null>(null);
  readonly selectedDayIndex = signal(0);
  readonly showAllSlots = signal(false);

  private static readonly VISIBLE_SLOT_COUNT = 3;

  // Slots arrive already sorted by StartDate from the API; past departures are dropped here so
  // the month tabs and cards never offer a date that has already gone.
  readonly upcomingSlots = computed(() => {
    const today = toLocalDateKey(new Date());
    return (this.trip()?.dateSlots ?? []).filter((s) => s.startDate.slice(0, 10) >= today);
  });

  /** First departure that can still be booked online — drives the notice above "About this trip". */
  readonly nextOpenSlot = computed(() => this.upcomingSlots().find((s) => !s.isSoldOut && !s.isBookingClosed) ?? null);

  // One tab per calendar month that has at least one upcoming departure, in chronological order.
  readonly slotMonths = computed(() => {
    const months: { key: string; label: string }[] = [];
    for (const s of this.upcomingSlots()) {
      const key = s.startDate.slice(0, 7);
      if (months.at(-1)?.key !== key) {
        months.push({ key, label: MONTH_NAMES[Number(key.slice(5, 7)) - 1] });
      }
    }
    return months;
  });

  readonly selectedMonth = signal<string | null>(null);

  readonly monthSlots = computed(() => {
    const month = this.selectedMonth();
    return this.upcomingSlots().filter((s) => s.startDate.startsWith(month ?? ''));
  });

  readonly visibleSlots = computed(() => {
    const slots = this.monthSlots();
    return this.showAllSlots() ? slots : slots.slice(0, TripDetailComponent.VISIBLE_SLOT_COUNT);
  });

  private heroTimer?: ReturnType<typeof setInterval>;

  // Day tabs only change when the customer picks one — no auto-advance.
  private readonly dayTabEls = viewChildren<ElementRef<HTMLButtonElement>>('dayTab');
  private readonly dayTabsEl = viewChild<ElementRef<HTMLDivElement>>('dayTabsEl');

  tripId!: number;
  private clientRequestId: string | null = null;
  // The date/seats/pickup the current booking request was created with. `key` names the dates:
  // "slot:12" for a fixed departure, "custom:2:2026-12-05" for the group's own dates.
  private lastRequest: BookingParams | null = null;
  // An unpaid request set aside when the popup was closed or "Edit details" was used.
  private draft: ({ result: CreateBookingResult } & BookingParams) | null = null;

  // ---------- "Choose your own dates" (custom) ----------
  // Display only: the API prices every custom booking itself from the trip's stored group-size bands.

  /** What the trip offers on its own dates; null until loaded, or when it offers none. */
  readonly customOptions = signal<CustomDateOptions | null>(null);
  readonly customOffered = computed(() => (this.customOptions()?.durations.length ?? 0) > 0);
  /** Fixed departure, or the group's own dates. */
  readonly bookingMode = signal<'fixed' | 'custom'>('fixed');
  readonly customNights = signal<number | null>(null);
  /** "2026-12-05" */
  readonly customStart = signal('');
  readonly customDuration = computed(() => this.customOptions()?.durations.find((d) => d.nights === this.customNights()) ?? null);
  /**
   * Overnight journey both ways: the start is the night the group leaves; the road nights aren't counted.
   * With "Customize your trip" only a group leaving from Bhubaneswar travels overnight (same rule as the API).
   */
  readonly customOvernight = computed(
    () => !!this.customOptions()?.overnightTravel && (!this.builderMode() || this.tripPlan().departure !== CustomTripDeparture.Destination),
  );
  /** Back in Bhubaneswar: start + nights, plus the two road nights with overnight travel (10th, 1 night → 13th). */
  readonly customEnd = computed(() =>
    this.customStart() && this.customDuration() ? addNights(this.customStart(), this.customDuration()!.nights + (this.customOvernight() ? 2 : 0)) : null,
  );
  /** The days actually spent on the trip (with overnight travel, the day after leaving to the day before getting back). */
  readonly customTripDays = computed(() => {
    const start = this.customStart();
    const end = this.customEnd();
    if (!start || !end) return null;
    return this.customOvernight() ? { first: addNights(start, 1), last: addNights(end, -1) } : { first: start, last: end };
  });
  readonly customStartError = computed(() => {
    const o = this.customOptions();
    const start = this.customStart();
    if (!o || !start) return null;
    if (start < o.earliestStartDate) return `Custom dates start at least ${o.minLeadDays} days from today — pick ${this.formatDay(o.earliestStartDate)} or later.`;
    if (start > o.latestStartDate) return `Please pick a start date on or before ${this.formatDay(o.latestStartDate)}.`;
    return null;
  });
  readonly customDatesReady = computed(() => !!this.customDuration() && !!this.customStart() && !this.customStartError());
  private readonly customQuoteResult = computed(() => {
    const d = this.customDuration();
    return d ? customQuote(d.bands, this.seats(), this.customOptions()!.advancePerPerson) : null;
  });
  /** Live price for the chosen length and group size (null while it can't be priced). */
  readonly customQuote = computed(() => {
    const q = this.customQuoteResult();
    return q && !('error' in q) ? q : null;
  });
  /** Why this group size can't be booked (outside 2–12…), shown instead of a price. */
  readonly customQuoteError = computed(() => {
    const q = this.customQuoteResult();
    return q && 'error' in q ? q.error : null;
  });
  /** Most travellers the custom bands allow (12 today). */
  readonly customMaxPersons = computed(() => this.customDuration()?.maxPersons ?? 12);
  readonly customMinPersons = computed(() => this.customDuration()?.minPersons ?? 2);
  /** Cheapest per-person price any custom package works out to — for the "from ₹…" teaser. */
  readonly customFromPrice = computed(() => {
    const prices = (this.customOptions()?.durations ?? []).flatMap((d) => d.bands.map((b) => Math.ceil(b.totalPrice / b.maxPersons)));
    return prices.length ? Math.min(...prices) : null;
  });

  // ---------- "Customize your trip" (departure / transport / stay / food) ----------
  // Steps: Travellers → Plan → Dates → Your trip is ready (price) → sign in / pay.
  // The price is always the API's: the page only sends the choices and shows the total it gets back.

  /** Set when the trip prices own dates from the group's choices instead of the group-size bands. */
  readonly builder = computed(() => this.customOptions()?.builder ?? null);
  readonly builderMode = computed(() => this.bookingMode() === 'custom' && !!this.builder());
  readonly tripPlan = signal<TripPlan>(emptyTripPlan());
  /** The choices to send — null until every required question is answered. */
  readonly planChoice = computed(() => tripPlanChoice(this.tripPlan()));
  /** "Bhubaneswar" or "Koraput". */
  readonly departurePlace = computed(() => {
    const b = this.builder();
    if (!b || !this.builderMode()) return 'Bhubaneswar';
    return this.tripPlan().departure === CustomTripDeparture.Destination ? b.destinationName : 'Bhubaneswar';
  });

  private readonly quoteRequest = computed<CustomTripQuoteRequest | null>(() => {
    const choice = this.planChoice();
    const nights = this.customNights();
    const persons = this.seats();
    const b = this.builder();
    if (!this.builderMode() || !b || !choice || nights === null || persons < b.minPersons || persons > b.maxPersons) return null;
    return { nights, persons, choice };
  });
  readonly tripQuote = signal<CustomTripQuote | null>(null);
  readonly tripQuoteError = signal<string | null>(null);
  readonly tripQuoteLoading = signal(false);
  /** The quote on screen is for exactly the current choices (not a stale one still being replaced). */
  readonly tripQuoteReady = computed(() => !!this.tripQuote() && !this.tripQuoteLoading() && !this.tripQuoteError());

  // Re-asks the API whenever a choice changes (debounced; the latest answer wins).
  private readonly quoteKeys = new Subject<string | null>();
  private readonly feedQuoteKeys = effect(() => {
    const r = this.quoteRequest();
    this.quoteKeys.next(r ? JSON.stringify(r) : null);
  });
  private readonly quoteSub = this.quoteKeys
    .pipe(
      distinctUntilChanged(),
      tap((key) => {
        this.tripQuoteLoading.set(!!key);
        this.tripQuoteError.set(null);
        if (!key) this.tripQuote.set(null);
      }),
      debounceTime(200),
      switchMap((key) =>
        key
          ? this.quoteService.getQuote(this.tripId, JSON.parse(key) as CustomTripQuoteRequest).pipe(
              map((q) => ({ q, error: null as string | null })),
              catchError((err) =>
                of({ q: null, error: (err?.error?.errors?.[0] as string | undefined) ?? err?.error?.message ?? 'Could not work out the price. Please try again.' }),
              ),
            )
          : of(null),
      ),
      takeUntilDestroyed(),
    )
    .subscribe((r) => {
      if (!r) return;
      this.tripQuote.set(r.q);
      this.tripQuoteError.set(r.error);
      this.tripQuoteLoading.set(false);
    });

  /** "Travellers" Continue: on to the plan. */
  confirmTravellers(): void {
    const b = this.builder();
    if (!b || this.seats() < b.minPersons || this.seats() > b.maxPersons) return;
    this.bookingStep.set('plan');
  }

  confirmPlan(): void {
    if (!this.planChoice()) return;
    this.ensureCustomDefaults();
    this.bookingStep.set('date');
  }

  /** "Proceed to Booking" on the final price: sign in (if needed), then the payment step. */
  proceedFromReview(): void {
    if (!this.tripQuoteReady()) return;
    this.bookingStep.set('flow');
    this.tryProceed();
  }

  // ---------- Itineraries per length (the main one + any "N Nights / N+1 Days" ones the admin added) ----------

  /** "1N / 2D" */
  shortLength(nights: number): string {
    return nights > 0 ? `${nights}N / ${nights + 1}D` : '1 Day';
  }

  private longLength(nights: number): string {
    return nights > 0 ? `${nights} ${nights === 1 ? 'Night' : 'Nights'} / ${nights + 1} Days` : '1 Day';
  }

  /**
   * Days / nights of a fixed departure — always from its own dates, exactly as the admin saw them when
   * creating it (overnight travel nights don't count). Same rule as the API's TripDuration.
   */
  slotLength(s: DateSlot): { days: number; nights: number } {
    const nights = Math.max(0, Math.round((Date.parse(s.endDate) - Date.parse(s.startDate)) / 86_400_000) - (s.overnightTravel ? 2 : 0));
    return { days: nights + 1, nights };
  }

  /**
   * One itinerary per trip length, shortest first, each labelled only by its length ("1 Night / 2 Days").
   * The main itinerary counts as the length of the trip's departures; if the admin also added an
   * itinerary for that same length, that one is shown (one tab per length).
   */
  readonly itineraryOptions = computed(() => {
    const t = this.trip();
    if (!t) return [];
    const byNights = new Map<number, ItineraryDay[]>();
    const mainDays: ItineraryDay[] = [];
    for (const d of t.itineraryDays) {
      if (d.nights == null) mainDays.push(d);
      else byNights.set(d.nights, [...(byNights.get(d.nights) ?? []), d]);
    }
    if (mainDays.length > 0) {
      const next = this.upcomingSlots()[0];
      const mainNights = next
        ? this.slotLength(next).nights
        : t.durationNights ?? Math.max(0, Math.max(...mainDays.map((d) => d.dayNumber)) - 1);
      if (!byNights.has(mainNights)) byNights.set(mainNights, mainDays);
    }
    return [...byNights.entries()]
      .sort(([a], [b]) => a - b)
      .map(([nights, days]) => ({
        key: String(nights),
        nights,
        days: [...days].sort((a, b) => a.dayNumber - b.dayNumber),
        label: this.longLength(nights),
      }));
  });

  readonly selectedItineraryKey = signal<string | null>(null);
  readonly shownItinerary = computed(() => {
    const options = this.itineraryOptions();
    return options.find((o) => o.key === this.selectedItineraryKey()) ?? options[0] ?? null;
  });
  /** The days of the itinerary being shown. */
  readonly shownDays = computed(() => this.shownItinerary()?.days ?? []);

  selectItinerary(key: string): void {
    this.selectedItineraryKey.set(key);
    this.selectedDayIndex.set(0);
    this.updateDayRail();
  }

  /** Picking a length for custom dates shows that length's itinerary, when the admin added one. */
  private readonly followCustomLength = effect(() => {
    const nights = this.customNights();
    if (this.bookingMode() !== 'custom' || nights === null) return;
    if (this.itineraryOptions().some((o) => o.nights === nights)) {
      this.selectedItineraryKey.set(String(nights));
      this.selectedDayIndex.set(0);
    }
  });

  /** Every length the trip comes in: its fixed departures, its per-length itineraries and its custom-dates lengths. */
  readonly tripLengths = computed(() => {
    const nights = new Set<number>();
    // Every upcoming departure's own length — departures of a trip can differ (1N on one date, 2N on another).
    for (const s of this.upcomingSlots()) nights.add(this.slotLength(s).nights);
    for (const o of this.itineraryOptions()) nights.add(o.nights);
    for (const d of this.customOptions()?.durations ?? []) nights.add(d.nights);
    return [...nights].sort((a, b) => a - b);
  });

  // ---------- WhatsApp: about this trip, with the dates and number of persons ----------

  readonly tripWa = inject(TripWhatsAppService);
  readonly waOpen = signal(false);
  /** "slot:<id>", "custom" or "undecided". */
  waDates = 'undecided';
  waPersons = 2;

  /** Requests made before this page opened (the counter outlives the page) don't reopen the dialog. */
  private readonly fabBaseline = this.tripWa.openRequests();
  private readonly openFromFab = effect(() => {
    if (this.tripWa.openRequests() > this.fabBaseline) untracked(() => this.openWhatsApp());
  });

  openWhatsApp(): void {
    const slot = this.selectedSlot();
    this.waDates = slot && !slot.isSoldOut && !slot.isBookingClosed ? `slot:${slot.tripDateSlotId}` : this.bookingMode() === 'custom' && this.customOffered() ? 'custom' : 'undecided';
    this.waPersons = Math.max(1, this.seats());
    this.waOpen.set(true);
  }

  sendWhatsApp(): void {
    const t = this.trip();
    if (!t) return;
    const persons = Math.max(1, Math.floor(+this.waPersons || 1));
    let dates = 'Not decided yet';
    if (this.waDates.startsWith('slot:')) {
      const s = (t.dateSlots ?? []).find((x) => `slot:${x.tripDateSlotId}` === this.waDates);
      if (s) dates = `${this.formatDay(s.startDate)} → ${this.formatDay(s.endDate)} (${this.shortLength(this.slotLength(s).nights)}, ₹${s.pricePerPerson.toLocaleString('en-IN')}/person)`;
    } else if (this.waDates === 'custom') {
      const d = this.customDuration();
      dates = this.customStart() && d
        ? `My own dates — ${d.label}, starting ${this.formatDay(this.customStart())}`
        : 'My own dates (private group)';
    }
    const message = [
      `Hi Ghumo Odisha! I'd like to book the "${t.title}" trip.`,
      `Dates: ${dates}`,
      `Number of persons: ${persons}`,
      'Please share the details.',
      typeof window !== 'undefined' ? window.location.href.split('?')[0] : '',
    ].filter(Boolean).join('\n');
    window.open(this.contactService.buildWhatsAppLink(message), '_blank', 'noopener');
    this.waOpen.set(false);
  }

  private formatDay(iso: string): string {
    return new Date(iso + 'T00:00:00').toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric' });
  }
  private justAuthenticated = false;

  readonly selectedSlot = computed<DateSlot | null>(() => {
    const slots = this.trip()?.dateSlots ?? [];
    return slots.find((s) => s.tripDateSlotId === this.selectedSlotId()) ?? null;
  });

  readonly includedItems = computed(() => {
    const inc = this.trip()?.inclusions;
    if (!inc) return [];
    const items: { key: InclusionKey; label: string; caption: string }[] = [];
    if (inc.breakfast) items.push({ key: 'breakfast', label: 'Breakfast included', caption: 'Breakfast' });
    if (inc.lunch) items.push({ key: 'lunch', label: 'Lunch included', caption: 'Lunch' });
    if (inc.dinner) items.push({ key: 'dinner', label: 'Dinner included', caption: 'Dinner' });
    if (inc.stay) items.push({ key: 'stay', label: 'AC room included', caption: 'AC Room' });
    if (inc.acVehicle) items.push({ key: 'acVehicle', label: 'AC vehicle included', caption: 'AC Vehicle' });
    if (inc.pushbackVehicle) items.push({ key: 'pushbackVehicle', label: 'Pushback vehicle included', caption: 'Pushback Vehicle' });
    if (inc.camping) items.push({ key: 'camping', label: 'Camping included', caption: 'Camping' });
    if (inc.bonfire) items.push({ key: 'bonfire', label: 'Bonfire included', caption: 'Bonfire' });
    if (inc.musicalNight) items.push({ key: 'musicalNight', label: 'Musical night included', caption: 'Musical Night' });
    if (inc.swimmingPool) items.push({ key: 'swimmingPool', label: 'Swimming pool included', caption: 'Swimming Pool' });
    if (inc.coordinator) items.push({ key: 'coordinator', label: 'Trip coordinator included', caption: 'Coordinator' });
    return items;
  });

  /**
   * Per-person price for the chosen departure (its own or early-booking price, from the API) — the
   * same price the server charges. Before a date is chosen, the trip's "From" price.
   */
  readonly pricePerPerson = computed(() => this.selectedSlot()?.pricePerPerson ?? this.trip()?.fromPrice ?? this.trip()?.amountPerPerson ?? 0);

  readonly totalAmount = computed(() => this.pricePerPerson() * this.seats());

  // What's actually collected via Razorpay to confirm the booking — ₹499/seat, same rate the
  // payment panel charges once the booking request exists. Never used to compute what's actually
  // charged; that's recomputed server-side from scratch.
  readonly bookingAdvance = computed(() => payNowFor(this.pricePerPerson(), this.seats(), this.couponDiscount()));

  /** Booking advance for one seat — what the "PAY ₹499 & CONFIRM BOOKING" button shows before seats are chosen. */
  get perSeatAdvance(): number {
    return payNowFor(this.pricePerPerson(), 1, 0);
  }

  // A customized trip starting at the destination has no Bhubaneswar pickup.
  readonly requiresPickupPoint = computed(
    () => (this.trip()?.pickupPoints.length ?? 0) > 0 && !(this.builderMode() && this.tripPlan().departure === CustomTripDeparture.Destination),
  );

  readonly showBookingModal = signal(false);
  readonly bookingStep = signal<BookingStep>('date');
  // Captured when the popup opens so the step bar keeps its "Sign in" step after sign-in succeeds.
  private readonly signInStepShown = signal(false);

  readonly roomsAllotted = computed(() => roomsForSeats(this.seats()));

  /** Travellers per room, spread as evenly as possible (5 seats → 2 rooms of 3 + 2). */
  readonly roomPlan = computed(() => {
    const seats = this.seats();
    const rooms = this.roomsAllotted();
    if (rooms === 0) return [];
    const base = Math.floor(seats / rooms);
    const extra = seats % rooms;
    return Array.from({ length: rooms }, (_, i) => {
      const guests = base + (i < extra ? 1 : 0);
      return { guests, icons: Array.from({ length: guests }, (_, g) => g) };
    });
  });

  readonly bookingSteps = computed(() => {
    const custom = this.bookingMode() === 'custom';
    const steps: { key: 'date' | 'seats' | 'plan' | 'review' | 'pickup' | 'signin' | 'summary'; label: string }[] = this.builderMode()
      ? [
          { key: 'seats', label: 'Travellers' },
          { key: 'plan', label: 'Plan' },
          { key: 'date', label: 'Dates' },
          { key: 'review', label: 'Price' },
        ]
      : [
          { key: 'date', label: custom ? 'Dates' : 'Date' },
          { key: 'seats', label: custom ? 'Group' : 'Seats' },
        ];
    if (this.requiresPickupPoint()) steps.push({ key: 'pickup', label: 'Pickup' });
    if (this.signInStepShown()) steps.push({ key: 'signin', label: 'Sign in' });
    steps.push({ key: 'summary', label: 'Summary' });
    return steps;
  });

  readonly activeStepIndex = computed(() => {
    const step = this.bookingStep();
    let key: string;
    if (step !== 'flow') key = step;
    else if (this.needsPickupSelection()) key = 'pickup';
    else if (this.showAuthModal() || this.showNamePrompt()) key = 'signin';
    else key = 'summary';
    return Math.max(0, this.bookingSteps().findIndex((s) => s.key === key));
  });

  // The pickup step stays open until "Continue" confirms a choice — picking a point alone doesn't advance.
  readonly pickupConfirmed = signal(false);
  readonly needsPickupSelection = computed(
    () => this.requiresPickupPoint() && !(this.pickupConfirmed() && this.selectedPickupPointId()) && !this.bookingResult(),
  );

  // ---------- "Complete your payment" reminder link: /trips/123?pay=<bookingId> ----------

  /** A checkout to reopen once the trip has loaded and the customer is signed in. */
  private pendingResumeId: number | null = null;

  private readonly resumeWhenReady = effect(() => {
    if (this.pendingResumeId !== null && this.trip() && this.auth.isAuthenticated()) {
      const id = this.pendingResumeId;
      this.pendingResumeId = null;
      this.resumeCheckout(id);
    }
  });

  /** Opens the booking popup on that checkout's payment step (the panel asks Razorpay first, so nobody pays twice). */
  private resumeCheckout(bookingId: number): void {
    this.bookingService.getMyBooking(bookingId).subscribe({
      next: (booking) => {
        if (booking.tripId !== this.tripId) return;
        if (booking.bookingStatus === BookingStatus.Confirmed || booking.bookingStatus === BookingStatus.Completed) {
          this.bookingResult.set({ booking, whatsAppMessage: '' });
          this.confirmedBooking.set(booking);
          this.paymentConfirmed.set(true);
          this.showBookingModal.set(true);
          this.bookingStep.set('flow');
          return;
        }
        if (booking.bookingStatus !== BookingStatus.AwaitingPayment && booking.bookingStatus !== BookingStatus.Pending) {
          this.toast.info('That booking request has closed. Please choose your date again — any payment made on it is refunded automatically.');
          return;
        }
        this.selectedSlotId.set(booking.tripDateSlotId ?? this.selectedSlotId());
        this.bookingMode.set(booking.isCustom ? 'custom' : 'fixed');
        this.bookingResult.set({ booking, whatsAppMessage: '' });
        this.submitError.set(null);
        this.showBookingModal.set(true);
        this.bookingStep.set('flow');
      },
      error: () => this.toast.info('Please choose your date again to complete the booking.'),
    });
  }

  ngOnInit(): void {
    const pay = Number(this.route.snapshot.queryParamMap.get('pay'));
    if (Number.isInteger(pay) && pay > 0) {
      this.pendingResumeId = pay;
      // Drop ?pay= so a refresh doesn't reopen the popup again.
      const [path] = this.location.path(false).split('?');
      this.location.replaceState(path);
      if (!this.auth.isAuthenticated()) this.loginModal.open();
    }
    this.wideQuery?.addEventListener('change', this.onWideChange);
    // A related-trip link opens another trip in this same component, so follow the route id.
    let first = true;
    this.route.paramMap.subscribe((params) => {
      this.tripId = parseTripId(params.get('id'));
      if (!first) window.scrollTo({ top: 0 });
      first = false;
      this.load();
    });
  }

  ngOnDestroy(): void {
    this.tripWa.onTripPage.set(false);
    this.wideQuery?.removeEventListener('change', this.onWideChange);
    this.stopHeroAutoplay();
  }

  private loadRelated(t: TripDetail): void {
    const names = new Set(t.destinations.map((d) => d.name.toLowerCase()));
    this.tripService.getTrips(1, 50).subscribe({
      next: (page) => {
        const others = page.items.filter((x) => x.tripId !== t.tripId);
        const shares = (x: TripSummary) => x.destinationNames.some((n) => names.has(n.toLowerCase()));
        this.relatedTrips.set([...others.filter(shares), ...others.filter((x) => !shares(x))].slice(0, 4));
      },
      error: () => this.relatedTrips.set([]),
    });
  }

  load(): void {
    this.state.set('loading');
    this.tripWa.onTripPage.set(true);
    this.selectedItineraryKey.set(null);
    this.tripService.getTrip(this.tripId).subscribe({
      next: (t) => {
        this.trip.set(t);
        this.showOfficialPath(t);
        this.loadRelated(t);
        const firstOpenSlot = this.upcomingSlots().find((s) => !s.isSoldOut && !s.isBookingClosed);
        this.selectedSlotId.set(firstOpenSlot?.tripDateSlotId ?? null);
        // Open on the month holding the next bookable departure (e.g. October if September is
        // empty or sold out), falling back to the first month that has any departure at all.
        this.selectedMonth.set(firstOpenSlot?.startDate.slice(0, 7) ?? this.slotMonths()[0]?.key ?? null);
        // No pickup point is pre-selected — choosing one is now an explicit step in the booking
        // popup, not a silently-applied default the customer might not notice.
        this.resetPickup();
        this.selectedDayIndex.set(0);
        this.showAllSlots.set(false);
        this.loadCustomDates(t.tripId);
        this.state.set('ready');
        this.startHeroAutoplay();
      },
      // A removed or unpublished trip: say so and point to the other trips (the server sends 404 for it too).
      error: (err) => this.state.set(err?.status === 404 ? 'not-found' : 'error'),
    });
  }

  /** "Choose your own dates" — shown only when the trip offers at least one length (a failure just hides it). */
  private loadCustomDates(tripId: number): void {
    this.customOptions.set(null);
    this.bookingMode.set('fixed');
    this.tripPlan.set(emptyTripPlan());
    this.tripService.getCustomDates(tripId).subscribe({
      next: (o) => {
        this.customOptions.set(o.durations.length > 0 ? o : null);
        // Every trip except Koraput starts from Bhubaneswar — no "where are you starting from?" question.
        if (o.builder && !o.builder.allowDestinationStart) this.tripPlan.set(emptyTripPlan(true));
      },
      error: () => this.customOptions.set(null),
    });
  }

  /** First length and the earliest allowed start, unless the customer already chose. */
  private ensureCustomDefaults(): void {
    const o = this.customOptions();
    if (!o) return;
    if (!this.customDuration()) this.customNights.set(o.durations[0].nights);
    if (!this.customStart()) this.customStart.set(o.earliestStartDate);
  }

  /** "Choose your own dates" in the sidebar / sticky bar: open the booking popup on the custom dates step. */
  openCustomBooking(): void {
    if (this.bookingResult()) {
      this.openBookingModal();
      return;
    }
    this.bookingMode.set('custom');
    this.openBookingModal();
  }

  /** The Fixed departures / Your own dates switch at the top of the date step. */
  chooseBookingMode(mode: 'fixed' | 'custom'): void {
    this.bookingMode.set(mode);
    if (mode === 'custom') this.ensureCustomDefaults();
    else this.resetTravellers(this.selectedSlot());
    // "Customize your trip" starts on Travellers; fixed departures on the date list.
    if (this.builder()) this.bookingStep.set(mode === 'custom' ? 'seats' : 'date');
  }

  // Swaps an old /trips/1 address for the readable /trips/1-puri-konark one in place (the server
  // 301-redirects direct visits; page tags come from SeoService for every navigation).
  private showOfficialPath(t: TripDetail): void {
    const path = tripPath(t.tripId, t.title);
    const [currentPath, query] = this.location.path(false).split('?');
    if (currentPath !== path) {
      this.location.replaceState(path, query ?? '');
    }

  }

  private startHeroAutoplay(): void {
    this.stopHeroAutoplay();
    if ((this.trip()?.photos.length ?? 0) > 1) {
      this.heroTimer = setInterval(() => this.nextHero(), 4500);
    }
  }

  private stopHeroAutoplay(): void {
    if (this.heroTimer) {
      clearInterval(this.heroTimer);
      this.heroTimer = undefined;
    }
  }




  // ---------- Itinerary agenda helpers ----------

  /** "8:00 AM" → { main: "8:00", suffix: "AM" }. Free text that doesn't look like a time is shown as-is. */
  splitTime(time: string): { main: string; suffix: string } {
    const m = /^\s*(\d{1,2}(?::\d{2})?)\s*([ap]\.?m\.?)?\s*$/i.exec(time ?? '');
    return m ? { main: m[1], suffix: (m[2] ?? '').replace(/\./g, '').toUpperCase() } : { main: time, suffix: '' };
  }

  /** Picks an icon for an itinerary activity from keywords in its text (order matters: first match wins). */
  activityKind(text: string): 'travel' | 'fun' | 'food' | 'temple' | 'water' | 'stay' | 'spot' {
    const t = (text ?? '').toLowerCase();
    if (/pick ?up|drop|depart|bus|drive|transfer|return|arriv|reach|travel/.test(t)) return 'travel';
    if (/bonfire|danc|music|party|fun|game|celebrat/.test(t)) return 'fun';
    if (/breakfast|lunch|dinner|tea|snack|meal|food|cook/.test(t)) return 'food';
    if (/temple|jagannath|shrine|church|monaster|heritage|museum|fort/.test(t)) return 'temple';
    if (/boat|beach|dolphin|lake|river|waterfall|swim|sea|island/.test(t)) return 'water';
    if (/check ?-?in|check ?-?out|stay|hotel|resort|camp|night|sleep|rest/.test(t)) return 'stay';
    return 'spot';
  }

  /** ‹ › on the day strip: shown only while there are more days off-screen that way. */
  private readonly reducedMotion = typeof window !== 'undefined' && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  readonly dayRailPrev = signal(false);
  readonly dayRailNext = signal(false);

  updateDayRail(): void {
    const el = this.dayTabsEl()?.nativeElement;
    if (!el) return;
    this.dayRailPrev.set(el.scrollLeft > 4);
    this.dayRailNext.set(el.scrollLeft + el.clientWidth < el.scrollWidth - 4);
  }

  /** Pages the day strip by most of its visible width. */
  scrollDays(direction: -1 | 1): void {
    const el = this.dayTabsEl()?.nativeElement;
    if (!el) return;
    el.scrollBy({ left: direction * el.clientWidth * 0.8, behavior: this.reducedMotion ? 'auto' : 'smooth' });
  }

  /** The itinerary shows two days at a time, one under the other: Day 1 + 2, then Day 3 + 4, … */
  readonly daysPerPage = 2;
  /** Index of the first day on the shown page (the page holding the selected day). */
  readonly dayPageStart = computed(() => Math.floor(this.selectedDayIndex() / this.daysPerPage) * this.daysPerPage);

  isDayOnPage(index: number): boolean {
    const start = this.dayPageStart();
    return index >= start && index < start + this.daysPerPage;
  }

  /** "Day 3" or "Days 3–4" for the page starting at `start` (null when there's no such page). */
  dayPageLabel(start: number): string | null {
    const days = this.shownDays();
    if (start < 0 || start >= days.length) return null;
    const last = days[Math.min(start + this.daysPerPage, days.length) - 1];
    return last === days[start] ? `Day ${days[start].dayNumber}` : `Days ${days[start].dayNumber}–${last.dayNumber}`;
  }

  /** "Arrival · Beach day" — the titles of the days on the page starting at `start`. */
  dayPageTitles(start: number): string {
    return this.shownDays()
      .slice(start, start + this.daysPerPage)
      .map((d) => d.title)
      .join(' · ');
  }

  /** Previous / next buttons under the shown days: move a whole page (two days); the page stays on the itinerary. */
  stepDay(direction: -1 | 1): void {
    const days = this.shownDays().length;
    const next = this.dayPageStart() + direction * this.daysPerPage;
    if (next < 0 || next >= days) return;
    this.selectDay(next);
    const section = this.dayTabsEl()?.nativeElement.closest('.tdsec') as HTMLElement | null;
    // Bring the day's heading back into view when the visitor was reading further down.
    if (section && section.getBoundingClientRect().top < 0) {
      window.scrollTo({ top: window.scrollY + section.getBoundingClientRect().top - 72, behavior: this.reducedMotion ? 'auto' : 'smooth' });
    }
  }

  /** Shows the chosen day and scrolls its tab into view within the tab strip. */
  selectDay(index: number): void {
    this.selectedDayIndex.set(index);

    // Scrolls only the tab strip itself — never scrollIntoView, which would also move the page.
    const container = this.dayTabsEl()?.nativeElement;
    const btn = this.dayTabEls()[index]?.nativeElement;
    if (container && btn) {
      const target = btn.offsetLeft - (container.clientWidth - btn.clientWidth) / 2;
      container.scrollTo({ left: target, behavior: 'smooth' });
    }
  }

  /** Only marks the choice — the visitor moves on with "Continue" (or goes back to seats). */
  selectPickupPoint(id: number): void {
    this.selectedPickupPointId.set(id);
  }

  confirmPickup(): void {
    if (!this.selectedPickupPointId()) return;
    this.pickupConfirmed.set(true);
    this.tryProceed();
  }

  private resetPickup(): void {
    this.selectedPickupPointId.set(null);
    this.pickupConfirmed.set(false);
  }

  selectMonth(key: string): void {
    this.selectedMonth.set(key);
    this.showAllSlots.set(false);
  }

  /** A date tapped in the gallery's departures roll or the sidebar list: pick it and open the booking popup on it. */
  bookFromRoll(slot: DateSlot): void {
    if (slot.isSoldOut || slot.isBookingClosed) return;
    this.selectSlot(slot);
    this.openBookingModal();
  }

  selectSlot(slot: DateSlot): void {
    if (slot.isSoldOut || slot.isBookingClosed) return;
    this.selectedSlotId.set(slot.tripDateSlotId);
    this.resetTravellers(slot);
  }

  /** One traveller to start with — a gent, or a lady when the gents' places on this date are full. */
  private resetTravellers(slot: DateSlot | null): void {
    const gentsOpen = !slot || slot.gentsLeft > 0;
    this.gents.set(gentsOpen ? 1 : 0);
    this.ladies.set(gentsOpen ? 0 : 1);
  }

  /** Most gents / ladies this booking can add: their own open places, and never past the seats left. */
  readonly gentsMax = computed(() => {
    const s = this.selectedSlot();
    return s ? Math.max(0, Math.min(s.gentsLeft, s.availableSeats - this.ladies())) : 0;
  });
  readonly ladiesMax = computed(() => {
    const s = this.selectedSlot();
    return s ? Math.max(0, Math.min(s.ladiesLeft, s.availableSeats - this.gents())) : 0;
  });

  private nextHero(): void {
    const total = this.trip()?.photos.length ?? 0;
    if (total === 0) return;
    this.heroIndex.set((this.heroIndex() + 1) % total);
  }

  // Demo only — no PDF generation wired up yet.
  downloadItineraryDemo(): void {
    this.toast.info("Itinerary PDF download is coming soon — we'll notify you when it's ready.");
  }

  openHighlight(h: TripHighlight): void {
    this.selectedHighlight.set(h);
  }

  /** Position of the open place in "What you'll see", in the same order as the cards on the page. */
  readonly highlightIndex = computed(() => {
    const open = this.selectedHighlight();
    return open ? (this.trip()?.highlights ?? []).findIndex((h) => h.tripHighlightId === open.tripHighlightId) : -1;
  });

  /** Back / next inside the open place's popup; wraps around at either end. */
  stepHighlight(direction: 1 | -1): void {
    const places = this.trip()?.highlights ?? [];
    const at = this.highlightIndex();
    if (places.length < 2 || at < 0) return;
    this.selectedHighlight.set(places[(at + direction + places.length) % places.length]);
  }

  // ---------- "About this trip" key facts (all from the trip's own data) ----------

  /** "Pickup from … +3 more" opens the full list of pickup points. */
  readonly showPickups = signal(false);


  readonly tripFacts = computed(() => {
    const t = this.trip();
    if (!t) return [];
    const facts: { icon: 'clock' | 'calendar' | 'pin' | 'tag'; label: string; value: string }[] = [];
    const today = new Date().toISOString().slice(0, 10);
    const next = [...t.dateSlots]
      .filter((s) => !s.isSoldOut && !s.isBookingClosed && s.startDate >= today)
      .sort((a, b) => a.startDate.localeCompare(b.startDate))[0] ?? t.dateSlots[0];
    if (next) {
      // The next departure's own length, from its dates (same rule as the API and the departure cards).
      // Overnight travel: the night out and the night back aren't trip nights (10 → 13 = 2 Days / 1 Night).
      const { days, nights } = this.slotLength(next);
      // More than one length (per-length itineraries / custom dates): list them all, e.g. "1N / 2D · 2N / 3D".
      const lengths = this.tripLengths();
      facts.push({ icon: 'clock', label: 'Duration', value: lengths.length > 1 ? lengths.map((n) => this.shortLength(n)).join(' · ') : `${days} Day${days === 1 ? '' : 's'}${nights ? ` · ${nights} Night${nights === 1 ? '' : 's'}` : ''}` });
      const d = new Date(next.startDate + 'T00:00:00');
      facts.push({ icon: 'calendar', label: 'Next departure', value: d.toLocaleDateString('en-IN', { day: 'numeric', month: 'short', weekday: 'short' }).replace('Sept', 'Sep') });
    } else if (this.tripLengths().length > 0) {
      // No fixed departure yet, but the trip comes in set lengths (custom dates).
      facts.push({ icon: 'clock', label: 'Duration', value: this.tripLengths().map((n) => this.shortLength(n)).join(' · ') });
    }
    if (t.pickupPoints.length > 0) {
      const extra = t.pickupPoints.length - 1;
      facts.push({ icon: 'pin', label: 'Pickup from', value: t.pickupPoints[0].location + (extra > 0 ? ` +${extra} more` : '') });
    }
    facts.push({ icon: 'tag', label: 'Starting from', value: `₹${t.fromPrice.toLocaleString('en-IN')} / person` });
    return facts;
  });

  // ---------- Photo rows ("What you'll see", "Where you'll stay", "How you'll travel") ----------
  // Arrows on desktop (same behaviour as the home page rows); swipe on mobile.

  private readonly hlScroll = viewChild<ElementRef<HTMLElement>>('hlScroll');
  private readonly stayScroll = viewChild<ElementRef<HTMLElement>>('stayScroll');
  private readonly travelScroll = viewChild<ElementRef<HTMLElement>>('travelScroll');
  private readonly moreScroll = viewChild<ElementRef<HTMLElement>>('moreScroll');
  readonly rowNav = signal<Record<PhotoRow, { prev: boolean; next: boolean }>>({
    hl: { prev: false, next: false },
    stay: { prev: false, next: false },
    travel: { prev: false, next: false },
    more: { prev: false, next: false },
  });
  private readonly rowNavSync = effect(() => {
    // Re-check whenever any row renders.
    this.hlScroll();
    this.stayScroll();
    this.travelScroll();
    this.moreScroll();
    setTimeout(() => this.updateAllRows());
  });

  private rowEl(row: PhotoRow): HTMLElement | undefined {
    const ref = row === 'hl' ? this.hlScroll() : row === 'stay' ? this.stayScroll() : row === 'travel' ? this.travelScroll() : this.moreScroll();
    return ref?.nativeElement;
  }

  updateRow(row: PhotoRow): void {
    const el = this.rowEl(row);
    if (!el) return;
    const state = { prev: el.scrollLeft > 2, next: el.scrollLeft + el.clientWidth < el.scrollWidth - 2 };
    const current = this.rowNav()[row];
    if (current.prev !== state.prev || current.next !== state.next) {
      this.rowNav.set({ ...this.rowNav(), [row]: state });
    }
  }

  private updateAllRows(): void {
    (['hl', 'stay', 'travel', 'more'] as const).forEach((r) => this.updateRow(r));
    this.updateDayRail();
  }

  /** Moves a row by one card. */
  scrollRow(row: PhotoRow, direction: 1 | -1): void {
    const el = this.rowEl(row);
    const card = el?.querySelector<HTMLElement>('.hlcard');
    if (!el || !card) return;
    const gap = parseFloat(getComputedStyle(el).columnGap) || 0;
    scrollRowBy(el, direction * (card.getBoundingClientRect().width + gap), '.hlcard');
  }

  // ---------- Photo viewer for "Where you'll stay" / "How you'll travel" ----------

  readonly photoViewer = signal<{ title: string; urls: string[]; index: number } | null>(null);

  openPhotos(title: string, urls: string[], index: number): void {
    this.photoViewer.set({ title, urls, index });
  }

  closePhotos(): void {
    this.photoViewer.set(null);
  }

  stepPhoto(direction: 1 | -1): void {
    const v = this.photoViewer();
    if (!v) return;
    this.photoViewer.set({ ...v, index: (v.index + direction + v.urls.length) % v.urls.length });
  }

  @HostListener('document:keydown', ['$event'])
  onViewerKeydown(event: KeyboardEvent): void {
    if (this.showPickups() && event.key === 'Escape') {
      this.showPickups.set(false);
      return;
    }
    if (this.photoViewer()) {
      if (event.key === 'Escape') this.closePhotos();
      else if (event.key === 'ArrowRight') this.stepPhoto(1);
      else if (event.key === 'ArrowLeft') this.stepPhoto(-1);
    } else if (this.selectedHighlight()) {
      if (event.key === 'Escape') this.closeHighlight();
      else if (event.key === 'ArrowRight') this.stepHighlight(1);
      else if (event.key === 'ArrowLeft') this.stepHighlight(-1);
    }
  }

  @HostListener('window:resize')
  onResize(): void {
    this.updateAllRows();
  }

  tripPhotoUrls(t: TripDetail): string[] {
    return t.photos.map((p) => p.imageUrl);
  }

  roomUrls(t: TripDetail): string[] {
    return t.roomPhotos.map((p) => p.imageUrl);
  }

  vehicleUrls(t: TripDetail): string[] {
    return t.vehiclePhotos.map((p) => p.imageUrl);
  }

  closeHighlight(): void {
    this.selectedHighlight.set(null);
  }

  // Opens the booking popup on "Confirm your date". Once a booking request exists the popup goes
  // straight back to its trip summary / payment step instead.
  openBookingModal(): void {
    this.submitError.set(null);
    this.showBookingModal.set(true);

    if (this.bookingResult()) {
      this.bookingStep.set('flow');
      return;
    }

    this.signInStepShown.set(!this.auth.isAuthenticated());
    // No fixed departure to book but own dates on offer → start on the custom dates step.
    if (this.bookingMode() === 'fixed' && !this.selectedSlot() && this.customOffered()) this.bookingMode.set('custom');
    if (this.bookingMode() === 'custom') this.ensureCustomDefaults();
    // Open the date step on the month of the currently selected departure.
    const slot = this.selectedSlot();
    if (slot) this.selectedMonth.set(slot.startDate.slice(0, 7));
    // "Customize your trip" starts with the number of travellers (it decides the vehicle).
    this.bookingStep.set(this.builderMode() ? 'seats' : 'date');
  }

  confirmDate(): void {
    if (this.builderMode()) {
      if (!this.customDatesReady()) return;
      this.bookingStep.set('review');
      return;
    }
    if (this.bookingMode() === 'custom') {
      if (!this.customDatesReady()) return;
      // Custom packages are for groups (2+): start from the smallest group this length allows.
      const min = this.customMinPersons();
      if (this.seats() < min) this.gents.set(Math.max(0, min - this.ladies()));
      this.bookingStep.set('seats');
      return;
    }
    if (!this.selectedSlot()) return;
    this.bookingStep.set('seats');
  }

  confirmSeats(): void {
    this.bookingStep.set('flow');
    this.tryProceed();
  }

  // "Edit details" on the trip summary: set the unpaid request aside and walk the popup again from
  // the date step. It is reused if nothing changes, or withdrawn when a new request is made.
  editBooking(): void {
    const booking = this.bookingResult()?.booking;
    if (!booking) return;
    this.setAsideBooking();
    this.resetPickup();
    this.submitError.set(null);
    if (booking.isCustom && booking.custom) {
      this.bookingMode.set('custom');
      this.customNights.set(booking.custom.nights);
      this.customStart.set(booking.startDate.slice(0, 10));
      const p = booking.custom.package;
      if (p) {
        const fromBbsr = p.departure === CustomTripDeparture.Bhubaneswar;
        // Own train tickets is the Train card with "No, I'll book my own".
        const byTrain = p.transport === CustomTripTransport.Train || p.transport === CustomTripTransport.OwnTrain;
        this.tripPlan.set({
          departure: p.departure,
          transport: fromBbsr ? (byTrain ? CustomTripTransport.Train : p.transport) : null,
          includeTrain: fromBbsr ? (byTrain ? p.transport === CustomTripTransport.Train : null) : p.trainIncluded,
          includeStay: p.stayIncluded,
          includeFood: p.foodIncluded,
        });
      }
    } else {
      this.bookingMode.set('fixed');
      this.selectedMonth.set(booking.startDate.slice(0, 7));
    }
    this.bookingStep.set(this.builderMode() ? 'seats' : 'date');
  }

  backToDate(): void {
    this.bookingStep.set('date');
  }

  // Keeps the chosen pickup point highlighted, so coming forward again only needs "Continue".
  backToSeats(): void {
    this.pickupConfirmed.set(false);
    // With "Customize your trip" the step before pickup is the final price.
    this.bookingStep.set(this.builderMode() ? 'review' : 'seats');
  }

  // Closing resets the trip page (sidebar back to the date picker + Continue). A paid or "pay
  // later" booking is kept as is; an unpaid one in progress is set aside as a draft.
  closeBookingModal(): void {
    this.showBookingModal.set(false);
    this.showAuthModal.set(false);
    this.showNamePrompt.set(false);
    this.setAsideBooking();
    // Reopening starts fresh: 1 seat, pickup to choose again (a matching draft is still reused).
    if (!this.bookingResult()) {
      this.resetPickup();
      this.resetTravellers(this.selectedSlot());
    }
    this.bookingStep.set('date');
  }

  private setAsideBooking(): void {
    const result = this.bookingResult();
    if (!result || this.paymentConfirmed()) return;
    this.draft = { result, ...this.lastRequest! };
    this.bookingResult.set(null);
  }

  // Walks the popup forward one step at a time: pickup point (if this trip needs one) → sign in
  // → name on file → create the booking request. Each step's own handler calls this again once
  // it's satisfied, so the popup always lands on whatever step is still outstanding.
  private tryProceed(): void {
    if (this.needsPickupSelection()) {
      return;
    }

    if (!this.auth.isAuthenticated()) {
      this.showAuthModal.set(true);
      return;
    }

    // A signed-in customer who signed up with just a phone number has no name on file yet —
    // ask for it now, before their first booking, rather than gating sign-in on it earlier.
    if (!this.auth.currentCustomer()?.name) {
      this.namePromptValue.set('');
      this.namePromptError.set(null);
      this.showNamePrompt.set(true);
      return;
    }

    if (this.bookingResult()) {
      return; // Already created — the popup's payment/result step takes over from here.
    }

    this.proceedToBooking();
  }

  private proceedToBooking(): void {
    const custom = this.bookingMode() === 'custom';
    const params: BookingParams = {
      // A customized trip's choices are part of what was requested — a change makes a new request.
      key: custom
        ? `custom:${this.customNights()}:${this.customStart()}${this.builderMode() ? ':' + JSON.stringify(this.planChoice()) : ''}`
        : `slot:${this.selectedSlot()!.tripDateSlotId}`,
      seats: this.seats(),
      gents: this.gents(),
      pickupId: this.selectedPickupPointId(),
    };

    // Same date, seats and pickup as the request set aside earlier → reuse it as is.
    const draft = this.draft;
    if (draft && draft.key === params.key && draft.seats === params.seats && draft.gents === params.gents && draft.pickupId === params.pickupId) {
      this.draft = null;
      this.lastRequest = params;
      this.bookingResult.set(draft.result);
      return;
    }

    this.submitting.set(true);
    this.submitError.set(null);

    // Details changed → withdraw the old unpaid request first (a status flip: nothing charged, no
    // seats held), so the customer never ends up with two open requests for this trip.
    if (draft) {
      this.draft = null;
      this.bookingService.cancelBooking(draft.result.booking.bookingId).subscribe({
        next: () => this.createRequest(params),
        error: () => this.createRequest(params),
      });
      return;
    }

    this.createRequest(params);
  }

  private createRequest(params: BookingParams): void {
    // One id per booking attempt — reused on any retry (network error, double-click) so the
    // backend can safely no-op a duplicate instead of creating a second booking.
    this.clientRequestId ??= crypto.randomUUID();

    // Custom dates send only the choices (length, start, gents, ladies) — the API prices them.
    const request$ = params.key.startsWith('custom:')
      ? this.bookingService.requestCustomBooking({
          tripId: this.tripId,
          nights: this.customNights()!,
          startDate: this.customStart(),
          maleCount: params.gents,
          femaleCount: params.seats - params.gents,
          pickupPointId: params.pickupId,
          clientRequestId: this.clientRequestId,
          customerNotes: null,
          agreedToTerms: true,
          package: this.builderMode() ? this.planChoice() : null,
        })
      : this.bookingService.requestBooking({
          tripId: this.tripId,
          tripDateSlotId: Number(params.key.slice('slot:'.length)),
          numberOfSeats: params.seats,
          maleCount: params.gents,
          femaleCount: params.seats - params.gents,
          customerNotes: null,
          clientRequestId: this.clientRequestId,
          pickupPointId: params.pickupId,
          // Accepted by continuing past the Seats step, which shows the "By continuing, you agree…" line.
          agreedToTerms: true,
        });

    request$
      .subscribe({
        next: (result) => {
          this.submitting.set(false);
          this.justAuthenticated = false;
          this.clientRequestId = null;
          this.lastRequest = params;
          this.bookingResult.set(result);
          // Closed while the request was being created → keep it as the draft, page stays reset.
          if (!this.showBookingModal()) this.setAsideBooking();
        },
        error: (err) => {
          this.submitting.set(false);
          const reason: string | undefined = err?.error?.errors?.[0] || (err?.status === 400 || err?.status === 409 ? err?.error?.message : undefined);
          if (this.justAuthenticated) {
            // The customer is signed in fine — only the booking step failed. Keep them signed in
            // and let them retry without repeating OTP verification.
            this.submitError.set(reason ?? 'Your account has been verified, but we could not create the booking request. Please try again.');
          } else if (reason) {
            // e.g. "A private trip needs at least 2 travellers" — the server's own check.
            this.submitError.set(reason);
          }
          this.justAuthenticated = false;
        },
      });
  }

  onAuthenticated(_response: CustomerAuthResponse): void {
    this.showAuthModal.set(false);
    this.justAuthenticated = true;
    // Resume the booking the customer was already mid-way through — no second "Book" click needed.
    this.tryProceed();
  }

  onAuthCancelled(): void {
    this.closeBookingModal();
  }

  submitNamePrompt(): void {
    const name = this.namePromptValue().trim();
    if (!name) {
      this.namePromptError.set('Enter your name.');
      return;
    }

    this.namePromptSubmitting.set(true);
    this.namePromptError.set(null);

    this.profileService.updateProfile({ name, email: this.auth.currentCustomer()?.email ?? null }).subscribe({
      next: () => {
        this.auth.restoreSession().subscribe(() => {
          this.namePromptSubmitting.set(false);
          this.showNamePrompt.set(false);
          this.tryProceed();
        });
      },
      error: () => {
        this.namePromptSubmitting.set(false);
        this.namePromptError.set('Could not save your name. Please try again.');
      },
    });
  }

  cancelNamePrompt(): void {
    this.closeBookingModal();
  }

  onPaymentConfirmed(): void {
    const bookingId = this.bookingResult()?.booking.bookingId;
    if (!bookingId) return;

    // Refetch rather than trust anything computed client-side — this is the server's own
    // record of what was actually charged/confirmed.
    this.bookingService.getMyBooking(bookingId).subscribe({
      next: (booking) => {
        this.confirmedBooking.set(booking);
        this.paymentConfirmed.set(true);
        this.invoiceEmail.set(this.auth.currentCustomer()?.email ?? '');
      },
    });
  }

  // ---------- Invoice by email (shown once the booking is confirmed) ----------

  readonly invoiceEmail = signal('');
  readonly sendingInvoiceEmail = signal(false);
  readonly invoiceEmailError = signal<string | null>(null);
  readonly invoiceEmailSentTo = signal<string | null>(null);

  emailInvoice(): void {
    const bookingId = this.bookingResult()?.booking.bookingId;
    const email = this.invoiceEmail().trim();
    if (!bookingId || this.sendingInvoiceEmail()) return;
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
      this.invoiceEmailError.set('Enter a valid email ID.');
      return;
    }

    this.sendingInvoiceEmail.set(true);
    this.invoiceEmailError.set(null);
    this.bookingService.emailInvoice(bookingId, email).subscribe({
      next: () => {
        this.sendingInvoiceEmail.set(false);
        this.invoiceEmailSentTo.set(email);
      },
      error: (err) => {
        this.sendingInvoiceEmail.set(false);
        this.invoiceEmailError.set(
          err?.status === 429
            ? 'Too many requests. Please try again in a few minutes.'
            : err?.error?.errors?.[0] || err?.error?.message || 'Could not send the invoice. Please try again.',
        );
      },
    });
  }

  downloadInvoice(): void {
    const booking = this.bookingResult()?.booking;
    const bookingId = booking?.bookingId;
    if (!bookingId || this.downloadingInvoice()) return;

    this.downloadingInvoice.set(true);
    this.bookingService.downloadInvoice(bookingId).subscribe({
      next: (blob) => {
        downloadFile(blob, `GhumoOdisha-Invoice-${booking.bookingReference}.pdf`);
        this.downloadingInvoice.set(false);
      },
      error: () => this.downloadingInvoice.set(false),
    });
  }

  onCouponChange(selection: CouponSelection | null): void {
    this.coupon.set(selection);
  }
}
