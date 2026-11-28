import { Injectable, signal } from '@angular/core';

/**
 * Lets the floating WhatsApp button (on every page) hand over to the trip page while one is open:
 * instead of a generic "tell me about your trips", the trip page asks for the dates and number of
 * persons and sends a message about that trip.
 */
@Injectable({ providedIn: 'root' })
export class TripWhatsAppService {
  /** True while a trip page is showing (it owns the "Chat on WhatsApp" dialog). */
  readonly onTripPage = signal(false);
  /** Bumped each time a WhatsApp button asks for the trip dialog. */
  readonly openRequests = signal(0);

  requestOpen(): void {
    this.openRequests.update((n) => n + 1);
  }
}
