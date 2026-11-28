import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AdminBookingService } from '../../../core/services/admin-booking.service';
import { AdminTripService } from '../../../core/services/admin-trip.service';
import { AdminCustomerService } from '../../../core/services/admin-customer.service';
import { AdminTripListItem, DateSlot } from '../../../core/models/trip.model';
import { AdminCustomerListItem } from '../../../core/models/customer.model';
import { BookingSource, OfflinePaymentMethods, PaymentMethod, PaymentMethodLabels, TripStatus } from '../../../core/models/enums.model';
import { ApiResponse } from '../../../core/models/api-response.model';
import { ToastService } from '../../../core/services/toast.service';
import { isUpcomingSlot } from '../../../shared/utils/date-key';

@Component({
  selector: 'app-booking-form',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './booking-form.component.html',
})
export class BookingFormComponent implements OnInit {
  private readonly bookingService = inject(AdminBookingService);
  private readonly tripService = inject(AdminTripService);
  private readonly customerService = inject(AdminCustomerService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);

  readonly BookingSource = BookingSource;
  readonly paymentMethods = OfflinePaymentMethods;
  readonly PaymentMethodLabels = PaymentMethodLabels;

  readonly trips = signal<AdminTripListItem[]>([]);
  readonly slots = signal<DateSlot[]>([]);
  readonly customerResults = signal<AdminCustomerListItem[]>([]);
  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);

  isNewCustomer = false;
  customerSearch = '';
  selectedCustomer: AdminCustomerListItem | null = null;

  newCustomerName = '';
  newCustomerPhoneNumber = '';
  newCustomerEmail = '';

  selectedTripId: number | null = null;
  selectedSlotId: number | null = null;
  numberOfSeats = 1;
  amountPaid: number | null = null;
  discountAmount: number | null = null;
  paymentMethod: PaymentMethod = PaymentMethod.Upi;
  paymentReference = '';
  bookingSource: BookingSource = BookingSource.Phone;
  adminNotes = '';

  ngOnInit(): void {
    this.tripService.getTrips(1, 100, undefined, TripStatus.Active).subscribe((r) => this.trips.set(r.items));
    this.applyPrefill();
  }

  /**
   * Opened from Admin → CRM ("Create booking" / "Convert to booking"): customer, trip, date and seats
   * arrive in the URL. Only a convenience — the server still recomputes every price and seat check.
   */
  private applyPrefill(): void {
    const q = this.route.snapshot.queryParamMap;
    const customerId = Number(q.get('customerId'));
    const tripId = Number(q.get('tripId'));
    const slotId = Number(q.get('slotId'));
    const seats = Number(q.get('seats'));

    if (customerId) {
      this.customerService.getCustomer(customerId).subscribe({
        next: (c) => this.pickCustomer({
          customerId: c.customerId,
          name: c.name,
          phoneNumber: c.phoneNumber,
          email: c.email,
          tripCount: c.totalBookings,
          confirmedBookingCount: c.confirmedBookingCount,
          totalAmount: c.totalAmount,
          advancePaid: c.advancePaid,
          remaining: c.remaining,
        }),
        error: () => undefined,
      });
    }

    if (seats > 0) this.numberOfSeats = seats;
    if (tripId) {
      this.selectedTripId = tripId;
      this.tripService.getTrip(tripId).subscribe((t) => {
        this.slots.set(t.dateSlots.filter(isUpcomingSlot));
        if (slotId && t.dateSlots.some((s) => s.tripDateSlotId === slotId)) this.selectedSlotId = slotId;
      });
    }
  }

  onCustomerSearchChange(): void {
    if (!this.customerSearch) {
      this.customerResults.set([]);
      return;
    }

    this.customerService.getCustomers(1, 10, this.customerSearch).subscribe((r) => this.customerResults.set(r.items));
  }

  pickCustomer(customer: AdminCustomerListItem): void {
    this.selectedCustomer = customer;
    this.customerResults.set([]);
    this.customerSearch = `${customer.name} — ${customer.phoneNumber ?? customer.email ?? ""}`;
  }

  onTripChange(): void {
    this.selectedSlotId = null;
    this.slots.set([]);
    if (!this.selectedTripId) return;

    this.tripService.getTrip(this.selectedTripId).subscribe((t) => this.slots.set(t.dateSlots.filter(isUpcomingSlot)));
  }

  /** Per-person price for the chosen departure (its own or early-booking price), else the trip's. Preview only. */
  get selectedTripPrice(): number {
    const slot = this.slots().find((s) => s.tripDateSlotId === this.selectedSlotId);
    return slot?.pricePerPerson ?? this.trips().find((t) => t.tripId === this.selectedTripId)?.amountPerPerson ?? 0;
  }

  get tripTotal(): number {
    return this.selectedTripPrice * this.numberOfSeats;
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

  submit(): void {
    this.errorMessage.set(null);

    if (!this.selectedTripId || !this.selectedSlotId || this.numberOfSeats <= 0) {
      this.errorMessage.set('Choose a trip, a date and the number of seats.');
      return;
    }

    if (!this.isNewCustomer && !this.selectedCustomer) {
      this.errorMessage.set('Search for and select an existing customer, or switch to "New customer".');
      return;
    }

    if (this.isNewCustomer && (!this.newCustomerName || !this.newCustomerPhoneNumber)) {
      this.errorMessage.set('Enter the new customer\'s name and phone number.');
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

    this.submitting.set(true);

    this.bookingService
      .createManualBooking({
        customerId: this.isNewCustomer ? null : this.selectedCustomer!.customerId,
        newCustomerName: this.isNewCustomer ? this.newCustomerName : null,
        newCustomerPhoneNumber: this.isNewCustomer ? this.newCustomerPhoneNumber : null,
        newCustomerEmail: this.isNewCustomer ? this.newCustomerEmail || null : null,
        tripId: this.selectedTripId,
        tripDateSlotId: this.selectedSlotId,
        numberOfSeats: this.numberOfSeats,
        amountPaid: paid,
        paymentMethod: this.paymentMethod,
        paymentReference: this.paymentReference.trim() || null,
        bookingSource: this.bookingSource,
        adminNotes: this.adminNotes || null,
        discountAmount: this.discount,
      })
      .subscribe({
        next: (res) => {
          this.submitting.set(false);
          this.toast.success('Booking confirmed and payment recorded.');
          this.router.navigate(['/admin/bookings', res.bookingId]);
        },
        error: (err: HttpErrorResponse) => {
          this.submitting.set(false);
          const body = err.error as ApiResponse<unknown> | undefined;
          this.errorMessage.set(body?.message ?? 'Could not create the booking.');
        },
      });
  }
}
