import { Component, computed, input, model } from '@angular/core';
import { CustomBuilderOptions, CustomBuilderVehicle, CustomTripChoice } from '../../core/models/custom-dates.model';
import { CustomTripDeparture, CustomTripTransport } from '../../core/models/custom-trip.enums';

/** The group's answers so far — null until each question is answered (all are required). */
export interface TripPlan {
  departure: CustomTripDeparture | null;
  /** Bhubaneswar: the card picked — Train or PrivateVehicle (own tickets is Train + includeTrain false). */
  transport: CustomTripTransport | null;
  /** "Should we book your train tickets?" — Bhubaneswar by train, or a destination start. */
  includeTrain: boolean | null;
  includeStay: boolean | null;
  includeFood: boolean | null;
}

/** A fresh plan. Trips without a destination start begin (and stay) on Bhubaneswar, so that question is never asked. */
export const emptyTripPlan = (fromBhubaneswarOnly = false): TripPlan => ({
  departure: fromBhubaneswarOnly ? CustomTripDeparture.Bhubaneswar : null,
  transport: null,
  includeTrain: null,
  includeStay: null,
  includeFood: null,
});

/** The choices to send to the API once every question for the chosen departure is answered; null before that. */
export function tripPlanChoice(p: TripPlan): CustomTripChoice | null {
  if (p.departure === null || p.includeStay === null || p.includeFood === null) return null;
  if (p.departure === CustomTripDeparture.Bhubaneswar) {
    if (p.transport === null) return null;
    let transport = p.transport;
    if (transport === CustomTripTransport.Train) {
      // By train: we book the tickets, or the group books its own (no train fare).
      if (p.includeTrain === null) return null;
      transport = p.includeTrain ? CustomTripTransport.Train : CustomTripTransport.OwnTrain;
    }
    return { departure: p.departure, transport, includeTrain: false, includeStay: p.includeStay, includeFood: p.includeFood };
  }
  if (p.includeTrain === null) return null;
  return { departure: p.departure, transport: null, includeTrain: p.includeTrain, includeStay: p.includeStay, includeFood: p.includeFood };
}

/**
 * "Customize your trip" plan step: where the group starts, how it travels, and whether stay and food
 * are included. Only choices — no prices here; the parent shows the API's total.
 * The vehicle shown is the smallest that fits the group (display only — the API assigns it).
 */
@Component({
  selector: 'app-custom-trip-plan',
  standalone: true,
  styles: `
    :host { display: block; }
    .q { display: block; margin: 16px 0 8px; font-size: 12.5px; font-weight: 600; color: var(--ink); }
    .q:first-child { margin-top: 4px; }
    .cards { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .card { display: flex; gap: 10px; align-items: flex-start; padding: 12px; border: 1.5px solid var(--line); border-radius: var(--radius-control);
      background: #fff; font: inherit; color: var(--ink); text-align: left; cursor: pointer; transition: border-color .15s, background .15s; }
    .card:hover { border-color: #C9CED0; }
    .card.on { border-color: var(--accent); background: var(--accent-soft); }
    .card .ic { flex-shrink: 0; display: grid; place-items: center; width: 34px; height: 34px; border-radius: 10px; background: #F1F3F4; color: var(--muted); }
    .card.on .ic { background: #fff; color: var(--accent); }
    .card b { display: block; font-size: 13.5px; font-weight: 600; }
    .card.on b { color: var(--accent); }
    .card small { display: block; margin-top: 2px; font-size: 11.5px; line-height: 1.4; color: var(--muted); }
    .yn { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .yn button { padding: 10px; border: 1.5px solid var(--line); border-radius: var(--radius-control); background: #fff; font: inherit; font-size: 13.5px; font-weight: 600; color: var(--ink); cursor: pointer; }
    .yn button.on { border-color: var(--accent); background: var(--accent-soft); color: var(--accent); }
    .veh { display: flex; gap: 12px; align-items: center; margin-top: 10px; padding: 12px; border: 1px solid #D3EBE2; border-radius: var(--radius-card); background: var(--accent-soft); }
    .veh .ic { flex-shrink: 0; display: grid; place-items: center; width: 44px; height: 44px; border-radius: 12px; background: #fff; color: var(--accent); }
    .veh small { display: block; font-size: 11px; font-weight: 600; letter-spacing: .02em; text-transform: uppercase; color: var(--accent); }
    .veh b { display: block; font-size: 14px; font-weight: 600; }
    .veh p { margin: 2px 0 0; font-size: 12px; line-height: 1.45; color: var(--muted); }
    .hint { margin: 6px 2px 0; font-size: 11.5px; color: var(--muted); }
  `,
  template: `
    <!-- Only Koraput lets groups join at the destination; every other trip starts from Bhubaneswar. -->
    @if (options().allowDestinationStart) {
    <span class="q" id="cpDep">Where are you starting from?</span>
    <div class="cards" role="radiogroup" aria-labelledby="cpDep">
      <button type="button" role="radio" class="card" [class.on]="plan().departure === D.Bhubaneswar" [attr.aria-checked]="plan().departure === D.Bhubaneswar" (click)="setDeparture(D.Bhubaneswar)">
        <span class="ic" aria-hidden="true"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M3 21h18M5 21V7l7-4 7 4v14M9 21v-6h6v6"></path></svg></span>
        <span><b>Bhubaneswar</b><small>By train or private vehicle</small></span>
      </button>
      <button type="button" role="radio" class="card" [class.on]="plan().departure === D.Destination" [attr.aria-checked]="plan().departure === D.Destination" (click)="setDeparture(D.Destination)">
        <span class="ic" aria-hidden="true"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 21s-6.5-5.9-6.5-11A6.5 6.5 0 0 1 18.5 10c0 5.1-6.5 11-6.5 11z"></path><circle cx="12" cy="10" r="2.3"></circle></svg></span>
        <span><b>{{ options().destinationName }}</b><small>Local vehicle included</small></span>
      </button>
    </div>
    }

    @if (plan().departure === D.Bhubaneswar) {
      <span class="q" id="cpTr">How would you like to travel from Bhubaneswar?</span>
      <div class="cards" role="radiogroup" aria-labelledby="cpTr">
        <button type="button" role="radio" class="card" [class.on]="plan().transport === T.Train" [attr.aria-checked]="plan().transport === T.Train" (click)="chooseTransport(T.Train)">
          <span class="ic" aria-hidden="true"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="5" y="3" width="14" height="14" rx="3"></rect><path d="M5 11h14M9 21l-2-4M15 21l2-4"></path><circle cx="9" cy="14" r=".8"></circle><circle cx="15" cy="14" r=".8"></circle></svg></span>
          <span><b>Train</b><small>We book the tickets, or you book your own</small></span>
        </button>
        <button type="button" role="radio" class="card" [class.on]="plan().transport === T.PrivateVehicle" [attr.aria-checked]="plan().transport === T.PrivateVehicle" (click)="chooseTransport(T.PrivateVehicle)">
          <span class="ic" aria-hidden="true"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M5 17h14v-5l-2-5H7l-2 5z"></path><path d="M5 12h14"></path><circle cx="8" cy="17" r="2"></circle><circle cx="16" cy="17" r="2"></circle></svg></span>
          <span><b>Private vehicle</b><small>Door to door, just your group</small></span>
        </button>
      </div>

      @if (plan().transport === T.Train) {
        <!-- Booking their own tickets leaves the train fare out of the price. -->
        <span class="q" id="cpBook">Should we book your train tickets?</span>
        <div class="yn" role="radiogroup" aria-labelledby="cpBook">
          <button type="button" role="radio" [class.on]="plan().includeTrain === true" [attr.aria-checked]="plan().includeTrain === true" (click)="set({ includeTrain: true })">Yes, book them</button>
          <button type="button" role="radio" [class.on]="plan().includeTrain === false" [attr.aria-checked]="plan().includeTrain === false" (click)="set({ includeTrain: false })">No, I'll book my own</button>
        </div>
        @if (plan().includeTrain === false) {
          <p class="hint">You'll book your own train tickets to {{ options().destinationName }} — they aren't included in the price.</p>
        }
      }
    }

    @if (plan().departure === D.Destination) {
      <span class="q" id="cpTrain">Should we include train tickets?</span>
      <div class="yn" role="radiogroup" aria-labelledby="cpTrain">
        <button type="button" role="radio" [class.on]="plan().includeTrain === true" [attr.aria-checked]="plan().includeTrain === true" (click)="set({ includeTrain: true })">Yes</button>
        <button type="button" role="radio" [class.on]="plan().includeTrain === false" [attr.aria-checked]="plan().includeTrain === false" (click)="set({ includeTrain: false })">No</button>
      </div>
    }

    @if (showVehicle() && vehicle(); as v) {
      <div class="veh" aria-live="polite">
        <span class="ic" aria-hidden="true">
          @if (v.maxPassengers > 6) {
            <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M2 16V7a2 2 0 0 1 2-2h12l4 5v6z"></path><path d="M2 11h18M7 5v6M12 5v6"></path><circle cx="6" cy="17" r="2"></circle><circle cx="16" cy="17" r="2"></circle></svg>
          } @else {
            <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M5 17h14v-5l-2-5H7l-2 5z"></path><path d="M5 12h14"></path><circle cx="8" cy="17" r="2"></circle><circle cx="16" cy="17" r="2"></circle></svg>
          }
        </span>
        <div>
          <small>Recommended for {{ persons() }} {{ persons() === 1 ? 'traveller' : 'travellers' }}</small>
          <b>{{ v.name }}</b>
          @if (v.examples.length) { <p>{{ v.examples.join(' · ') }}</p> }
        </div>
      </div>
    }

    <span class="q" id="cpStay">Do you want accommodation included?</span>
    <div class="yn" role="radiogroup" aria-labelledby="cpStay">
      <button type="button" role="radio" [class.on]="plan().includeStay === true" [attr.aria-checked]="plan().includeStay === true" (click)="set({ includeStay: true })">Yes</button>
      <button type="button" role="radio" [class.on]="plan().includeStay === false" [attr.aria-checked]="plan().includeStay === false" (click)="set({ includeStay: false })">No</button>
    </div>

    <span class="q" id="cpFood">Do you want food included?</span>
    <div class="yn" role="radiogroup" aria-labelledby="cpFood">
      <button type="button" role="radio" [class.on]="plan().includeFood === true" [attr.aria-checked]="plan().includeFood === true" (click)="set({ includeFood: true })">Yes</button>
      <button type="button" role="radio" [class.on]="plan().includeFood === false" [attr.aria-checked]="plan().includeFood === false" (click)="set({ includeFood: false })">No</button>
    </div>
  `,
})
export class CustomTripPlanComponent {
  readonly D = CustomTripDeparture;
  readonly T = CustomTripTransport;

  readonly options = input.required<CustomBuilderOptions>();
  readonly persons = input.required<number>();
  readonly plan = model.required<TripPlan>();

  /** Smallest vehicle that fits everyone — what the API will assign. */
  readonly vehicle = computed<CustomBuilderVehicle | null>(
    () => [...this.options().vehicles].sort((a, b) => a.maxPassengers - b.maxPassengers).find((v) => v.maxPassengers >= this.persons()) ?? null,
  );

  /** A vehicle comes with a private-vehicle or destination start; Bhubaneswar by train is train only. */
  readonly showVehicle = computed(() => {
    const p = this.plan();
    return p.departure === CustomTripDeparture.Destination || p.transport === CustomTripTransport.PrivateVehicle;
  });

  setDeparture(departure: CustomTripDeparture): void {
    if (this.plan().departure === departure) return;
    // Transport questions differ per departure, so the other one's answers are cleared.
    this.set({ departure, transport: null, includeTrain: null });
  }

  /** Picking a different way to travel clears the "book your tickets?" answer, so it's asked fresh. */
  chooseTransport(transport: CustomTripTransport): void {
    if (this.plan().transport === transport) return;
    this.set({ transport, includeTrain: null });
  }

  set(change: Partial<TripPlan>): void {
    this.plan.update((p) => ({ ...p, ...change }));
  }
}
