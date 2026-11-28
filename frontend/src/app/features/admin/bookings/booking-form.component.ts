import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AdminBookingService } from '../../../core/services/admin-booking.service';
import { AdminTripService } from '../../../core/services/admin-trip.service';
import { AdminCustomerService } from '../../../core/services/admin-customer.service';
import { AdminCrmService } from '../../../core/services/admin-crm.service';
import { PublicTripService } from '../../../core/services/public-trip.service';
/** A customer picked in the search (admin customers, or the CRM agent's own CRM customers). */
interface CustomerPick {
  customerId: number;
  name: string;
  phoneNumber: string | null;
  email: string | null;
  tripCount?: number;
}
import { CreateManualBookingRequest } from '../../../core/models/booking.model';
import { CustomDateOptions, CustomDuration } from '../../../core/models/custom-dates.model';
import { BookingSource, OfflinePaymentMethods, PaymentMethod, PaymentMethodLabels, TripStatus } from '../../../core/models/enums.model';
import { ApiResponse } from '../../../core/models/api-response.model';
import { ToastService } from '../../../core/services/toast.service';
import { isUpcomingSlot, toLocalDateKey } from '../../../shared/utils/date-key';
import { addNights, customQuote, CustomQuote } from '../../../shared/utils/custom-pricing';
import { DatePickerComponent } from '../../../shared/components/date-picker.component';
import { roomsForSeats } from '../../../shared/utils/rooms';

interface TripOption {
  tripId: number;
  title: string;
  amountPerPerson: number;
}

/** A fixed departure in the date dropdown (from the admin trip, or the CRM picker for agents). */
interface SlotOption {
  tripDateSlotId: number;
  startDate: string;
  endDate: string;
  availableSeats: number;
  pricePerPerson: number;
  earlyBird: boolean;
}

/**
 * Phone / walk-in booking that's already paid. Two ways in:
 *  - Admin → Bookings → Add booking (any customer, or a new one);
 *  - Admin → CRM → customer → Create booking (`data.crm`): the customer is fixed to that CRM customer,
 *    trips and dates come from the CRM pickers, and it's the only way a CRM agent books.
 * Either a fixed departure or custom dates ("Choose your own dates"). Everything here is a preview —
 * the server recomputes the price and checks seats, dates and group size itself.
 */
@Component({
  selector: 'app-booking-form',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, DatePickerComponent],
  templateUrl: './booking-form.component.html',
})
export class BookingFormComponent implements OnInit {
  private readonly bookingService = inject(AdminBookingService);
  private readonly tripService = inject(AdminTripService);
  private readonly customerService = inject(AdminCustomerService);
  private readonly crm = inject(AdminCrmService);
  private readonly publicTrips = inject(PublicTripService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);

  readonly BookingSource = BookingSource;
  readonly paymentMethods = OfflinePaymentMethods;
  readonly PaymentMethodLabels = PaymentMethodLabels;

  /** Opened from a CRM customer: that customer only, CRM endpoints, back to the CRM page after. */
  readonly crmMode = !!this.route.snapshot.data['crm'];
  readonly crmCustomerId = Number(this.route.snapshot.paramMap.get('id')) || null;
  readonly crmCustomerLabel = signal('');

  readonly trips = signal<TripOption[]>([]);
  readonly slots = signal<SlotOption[]>([]);
  readonly customerResults = signal<CustomerPick[]>([]);
  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);

  /** "Choose your own dates" for the selected trip (null = the trip doesn't offer it). */
  readonly customOptions = signal<CustomDateOptions | null>(null);
  readonly todayKey = toLocalDateKey(new Date());

  isNewCustomer = false;
  customerSearch = '';
  selectedCustomer: CustomerPick | null = null;

  newCustomerName = '';
  newCustomerPhoneNumber = '';
  newCustomerEmail = '';

  selectedTripId: number | null = null;
  bookingType: 'fixed' | 'custom' = 'fixed';
  selectedSlotId: number | null = null;
  numberOfSeats = 1;
  customNights: number | null = null;
  customStart = '';
  gents = 2;
  ladies = 0;
  amountPaid: number | null = null;
  discountAmount: number | null = null;
  paymentMethod: PaymentMethod = PaymentMethod.Upi;
  paymentReference = '';
  bookingSource: BookingSource = BookingSource.Phone;
  adminNotes = '';
  /** Rooms allotted; null = the usual one room per two travellers. */
  rooms: number | null = null;

  ngOnInit(): void {
    if (this.crmMode) {
      this.crm.lookupTrips(true).subscribe((t) => this.trips.set(t));
    } else {
      this.tripService.getTrips(1, 100, undefined, TripStatus.Active).subscribe((r) => this.trips.set(r.items));
    }
    this.applyPrefill();
  }

  /**
   * Opened with customer, trip, date and seats in the URL (CRM "Create booking" / "Convert to booking").
   * Only a convenience — the server still recomputes every price and seat check.
   */
  private applyPrefill(): void {
    const q = this.route.snapshot.queryParamMap;
    const customerId = this.crmCustomerId ?? Number(q.get('customerId'));
    const tripId = Number(q.get('tripId'));
    const slotId = Number(q.get('slotId'));
    const seats = Number(q.get('seats'));

    if (this.crmMode && customerId) {
      this.crm.customer(customerId).subscribe({
        next: (c) => this.crmCustomerLabel.set(`${c.name} — ${c.phoneNumber ?? c.email ?? ''}`),
        error: () => this.errorMessage.set('This customer could not be loaded.'),
      });
    } else if (customerId) {
      this.customerService.getCustomer(customerId).subscribe({
        next: (c) => this.pickCustomer({
          customerId: c.customerId,
          name: c.name,
          phoneNumber: c.phoneNumber,
          email: c.email,
          tripCount: c.totalBookings,
        }),
        error: () => undefined,
      });
    }

    if (seats > 0) {
      this.numberOfSeats = seats;
      this.gents = seats;
    }
    if (tripId) {
      this.selectedTripId = tripId;
      this.loadTripDates(tripId, slotId || null);
    }
  }

  onCustomerSearchChange(): void {
    if (!this.customerSearch) {
      this.customerResults.set([]);
      return;
    }

    // From the CRM: only the CRM customers this person may see (an agent's own); otherwise every customer.
    if (this.crmMode) {
      this.crm.customers({ search: this.customerSearch, pageSize: 10 }).subscribe((r) => this.customerResults.set(r.items));
    } else {
      this.customerService.getCustomers(1, 10, this.customerSearch).subscribe((r) => this.customerResults.set(r.items));
    }
  }

  pickCustomer(customer: CustomerPick): void {
    this.selectedCustomer = customer;
    this.customerResults.set([]);
    this.customerSearch = `${customer.name} — ${customer.phoneNumber ?? customer.email ?? ''}`;
  }

  onTripChange(): void {
    this.selectedSlotId = null;
    this.slots.set([]);
    this.customOptions.set(null);
    this.bookingType = 'fixed';
    if (!this.selectedTripId) return;
    this.loadTripDates(this.selectedTripId, null);
  }

  /** The trip's upcoming fixed departures, and its custom-dates lengths and prices if it offers them. */
  private loadTripDates(tripId: number, preselectSlotId: number | null): void {
    const slots$: Observable<SlotOption[]> = this.crmMode
      ? new Observable<SlotOption[]>((sub) =>
          this.crm.lookupDepartures(tripId).subscribe({
            next: (d) => {
              sub.next(d.map((s) => ({ tripDateSlotId: s.tripDateSlotId, startDate: s.startDate, endDate: s.endDate, availableSeats: s.availableSeats, pricePerPerson: s.currentPrice, earlyBird: false })));
              sub.complete();
            },
            error: (e) => sub.error(e),
          }),
        )
      : new Observable<SlotOption[]>((sub) =>
          this.tripService.getTrip(tripId).subscribe({
            next: (t) => {
              sub.next(t.dateSlots.filter(isUpcomingSlot).map((s) => ({ tripDateSlotId: s.tripDateSlotId, startDate: s.startDate, endDate: s.endDate, availableSeats: s.availableSeats, pricePerPerson: s.pricePerPerson, earlyBird: !!s.earlyBirdEndsOn })));
              sub.complete();
            },
            error: (e) => sub.error(e),
          }),
        );

    slots$.subscribe((s) => {
      this.slots.set(s);
      if (preselectSlotId && s.some((x) => x.tripDateSlotId === preselectSlotId)) this.selectedSlotId = preselectSlotId;
    });

    this.publicTrips.getCustomDates(tripId).subscribe({
      next: (o) => {
        if (this.selectedTripId !== tripId) return;
        this.customOptions.set(o.durations.length ? o : null);
        if (o.durations.length && !this.customNights) this.customNights = o.durations[0].nights;
      },
      error: () => this.customOptions.set(null),
    });
  }

  setBookingType(type: 'fixed' | 'custom'): void {
    this.bookingType = type;
    if (type === 'custom' && this.gents + this.ladies < 2) this.gents = 2 - this.ladies;
  }

  // ---------- Custom dates (preview only — the server prices it from the stored bands) ----------

  get customDuration(): CustomDuration | null {
    return this.customOptions()?.durations.find((d) => d.nights === this.customNights) ?? null;
  }

  get customOvernight(): boolean {
    return !!this.customOptions()?.overnightTravel;
  }

  get customEnd(): string | null {
    const d = this.customDuration;
    return this.customStart && d ? addNights(this.customStart, d.nights + (this.customOvernight ? 2 : 0)) : null;
  }

  get persons(): number {
    return this.bookingType === 'custom' ? Math.max(0, (+this.gents || 0) + (+this.ladies || 0)) : this.numberOfSeats;
  }

  get customPrice(): CustomQuote | { error: string } | null {
    const d = this.customDuration;
    return d ? customQuote(d.bands, this.persons, this.customOptions()!.advancePerPerson) : null;
  }

  get customQuoteOk(): CustomQuote | null {
    const q = this.customPrice;
    return q && !('error' in q) ? q : null;
  }

  get customQuoteError(): string | null {
    const q = this.customPrice;
    return q && 'error' in q ? q.error : null;
  }

  // ---------- Totals (preview) ----------

  /** Per-person price: the custom package share, or the chosen departure's (own / early) price, else the trip's. */
  get selectedTripPrice(): number {
    if (this.bookingType === 'custom') return this.customQuoteOk?.perPerson ?? 0;
    const slot = this.slots().find((s) => s.tripDateSlotId === this.selectedSlotId);
    return slot?.pricePerPerson ?? this.trips().find((t) => t.tripId === this.selectedTripId)?.amountPerPerson ?? 0;
  }

  get tripTotal(): number {
    return this.selectedTripPrice * this.persons;
  }

  get discount(): number {
    return Math.max(0, this.discountAmount ?? 0);
  }

  // What the customer owes after the admin's discount (preview — the server recomputes it).
  get totalAmount(): number {
    return Math.max(0, this.tripTotal - this.discount);
  }

  get remaining(): number {
    return Math.max(0, this.totalAmount - (this.amountPaid ?? 0));
  }

  /** What "Rooms allotted" falls back to when left empty. */
  get defaultRooms(): number {
    return roomsForSeats(this.persons);
  }

  get cancelLink(): (string | number)[] {
    return this.crmMode && this.crmCustomerId ? ['/admin/crm/customers', this.crmCustomerId] : ['/admin/bookings'];
  }

  submit(): void {
    this.errorMessage.set(null);
    const custom = this.bookingType === 'custom';

    if (!this.selectedTripId) {
      this.errorMessage.set('Choose a trip.');
      return;
    }

    if (custom) {
      if (!this.customDuration || !this.customStart) {
        this.errorMessage.set('Choose the trip length and the start date.');
        return;
      }
      if (this.customQuoteError) {
        this.errorMessage.set(this.customQuoteError);
        return;
      }
    } else if (!this.selectedSlotId || this.numberOfSeats <= 0) {
      this.errorMessage.set('Choose a date and the number of seats.');
      return;
    }

    const choosesCustomer = !this.crmCustomerId;
    if (choosesCustomer && !this.isNewCustomer && !this.selectedCustomer) {
      this.errorMessage.set('Search for and select an existing customer, or switch to "New customer".');
      return;
    }

    if (choosesCustomer && this.isNewCustomer && (!this.newCustomerName || !this.newCustomerPhoneNumber)) {
      this.errorMessage.set('Enter the new customer\'s name and phone number.');
      return;
    }

    if (this.rooms != null && this.rooms > this.persons) {
      this.errorMessage.set('There can\'t be more rooms than travellers.');
      return;
    }

    if ((this.discountAmount ?? 0) < 0) {
      this.errorMessage.set('Discount cannot be negative.');
      return;
    }

    if (this.discount >= this.tripTotal) {
      this.errorMessage.set('Discount must be less than the trip total.');
      return;
    }

    const paid = this.amountPaid ?? 0;
    if (paid <= 0) {
      this.errorMessage.set('Enter the amount the customer has paid. A booking is only created once it is paid.');
      return;
    }

    if (paid > this.totalAmount) {
      this.errorMessage.set(this.discount > 0 ? 'Amount paid cannot be more than the total after discount.' : 'Amount paid cannot be more than the trip total.');
      return;
    }

    const newCustomer = choosesCustomer && this.isNewCustomer;
    const request: CreateManualBookingRequest = {
      customerId: this.crmCustomerId ?? (newCustomer ? null : this.selectedCustomer!.customerId),
      newCustomerName: newCustomer ? this.newCustomerName : null,
      newCustomerPhoneNumber: newCustomer ? this.newCustomerPhoneNumber : null,
      newCustomerEmail: newCustomer ? this.newCustomerEmail || null : null,
      tripId: this.selectedTripId,
      tripDateSlotId: custom ? null : this.selectedSlotId,
      numberOfSeats: this.persons,
      customNights: custom ? this.customNights : null,
      customStartDate: custom ? this.customStart : null,
      maleCount: custom ? +this.gents || 0 : null,
      femaleCount: custom ? +this.ladies || 0 : null,
      amountPaid: paid,
      paymentMethod: this.paymentMethod,
      paymentReference: this.paymentReference.trim() || null,
      bookingSource: this.bookingSource,
      adminNotes: this.adminNotes || null,
      discountAmount: this.discount,
      rooms: this.rooms && this.rooms > 0 ? Math.floor(this.rooms) : null,
    };

    this.submitting.set(true);
    const create$ = this.crmMode ? this.crm.createBooking(request) : this.bookingService.createManualBooking(request);
    create$.subscribe({
      next: (res) => {
        this.submitting.set(false);
        this.toast.success('Booking confirmed and payment recorded.');
        // From the CRM: back to the customer (a new one was just added to the CRM).
        if (this.crmMode) this.router.navigate(['/admin/crm/customers', (res as { customerId?: number }).customerId ?? this.crmCustomerId]);
        else this.router.navigate(['/admin/bookings', res.bookingId]);
      },
      error: (err: HttpErrorResponse) => {
        this.submitting.set(false);
        const body = err.error as (ApiResponse<unknown> & { errors?: string[] }) | undefined;
        this.errorMessage.set(body?.errors?.[0] ?? body?.message ?? 'Could not create the booking.');
      },
    });
  }
}
