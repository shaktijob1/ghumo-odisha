import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AdminCustomBuilder, AdminCustomVehicle, CustomBuilderSettings, CustomTripRates } from '../../../core/models/custom-dates.model';
import { AdminCustomBuilderService } from '../../../core/services/admin-custom-builder.service';
import { ToastService } from '../../../core/services/toast.service';

const nightsLabel = (n: number) => `${n} Night${n === 1 ? '' : 's'} / ${n + 1} Days`;

/** The editable copy of the saved rates (listed field by field — what the save request sends). */
const toForm = (b: AdminCustomBuilder): CustomBuilderSettings => ({
  isEnabled: b.isEnabled,
  destinationName: b.destinationName,
  allowDestinationStart: b.allowDestinationStart,
  minNights: b.minNights,
  maxNights: b.maxNights,
  minPersons: b.minPersons,
  trainTicketPrice: b.trainTicketPrice,
  trainTicketPerPerson: b.trainTicketPerPerson,
  addLocalVehicleWithTrain: b.addLocalVehicleWithTrain,
  vehicles: b.vehicles.map((v) => ({ ...v })),
});

/**
 * Admin → Edit trip → "Customize your trip": this trip's own vehicles (priced by group size), train
 * fare and lengths — plus the stay, food and agency rates, which are ONE set for every trip (saved
 * separately). When switched on it replaces the group-size bands on the website. The API validates
 * and stores everything and prices every booking from it; the customer only ever sees the total.
 */
@Component({
  selector: 'app-trip-custom-builder',
  standalone: true,
  imports: [CommonModule, FormsModule],
  styles: `
    .tb-switch { display: flex; align-items: flex-start; gap: 10px; margin: 4px 0 14px; padding: 12px 14px; border: 1px solid #D3EBE2; border-radius: var(--radius-card); background: var(--accent-soft); cursor: pointer; }
    .tb-switch input { width: 18px; height: 18px; margin-top: 2px; accent-color: var(--accent); flex-shrink: 0; }
    .tb-switch b { display: block; font-size: 13.5px; }
    .tb-switch small { display: block; font-size: 12px; color: var(--muted); line-height: 1.5; }
    .tb-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 12px; }
    .tb-f { display: flex; flex-direction: column; gap: 5px; font-size: 12px; font-weight: 600; color: var(--muted); }
    .tb-f .inp { min-width: 0; }
    .tb-money { position: relative; }
    .tb-money .inp { padding-left: 24px; width: 100%; }
    .tb-money::before { content: '₹'; position: absolute; left: 10px; top: 50%; transform: translateY(-50%); color: var(--muted); font-size: 13px; }
    .tb-check { display: flex; align-items: center; gap: 8px; font-size: 12.5px; font-weight: 500; color: var(--ink); cursor: pointer; margin-top: 2px; }
    .tb-check input { width: 16px; height: 16px; accent-color: var(--accent); }
    .tb-h { margin: 18px 0 8px; font-size: 13px; font-weight: 600; }
    .tb-veh { border: 1px solid var(--line); border-radius: var(--radius-card); padding: 12px; margin-bottom: 10px; background: #fff;
      display: grid; grid-template-columns: minmax(0, 1.4fr) 90px minmax(0, 1fr) minmax(0, 1fr) 34px; gap: 10px; align-items: end; }
    .tb-veh .tb-ex { grid-column: 1 / -2; }
    .tb-x { border: 1px solid var(--line); background: #fff; border-radius: 10px; width: 34px; height: 34px; cursor: pointer; color: var(--danger); font-size: 16px; }
    .tb-note { margin: 0 0 12px; padding: 10px 12px; border-radius: var(--radius-control); background: var(--wait-bg); color: var(--wait); font-size: 12.5px; line-height: 1.5; }
    .tb-err { margin: 10px 0 0; padding: 10px 12px; border-radius: var(--radius-control); background: var(--danger-bg); color: var(--danger); font-size: 12.5px; }
    .tb-err li { margin-left: 16px; }
    .tb-shared { margin-top: 18px; padding: 14px; border: 1px dashed #BFDDD4; border-radius: var(--radius-card); background: var(--canvas); }
    .tb-shared .tb-h { margin-top: 0; display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .tb-tag { padding: 2px 8px; border-radius: var(--radius-pill); background: var(--accent-soft); color: var(--accent); font-size: 11px; font-weight: 600; }
    @media (max-width: 640px) {
      .tb-veh { grid-template-columns: minmax(0, 1fr) 80px 34px; }
      .tb-veh .tb-ex, .tb-veh .tb-p { grid-column: 1 / -1; }
    }
  `,
  template: `
    <div class="formsec">
      <h4>Customize your trip</h4>
      <div class="sub">
        Price own-dates trips from the group's choices: where they start, train or private vehicle, stay and food.
        The vehicle is picked automatically — the smallest one that fits the whole group. Customers only see the final total.
      </div>

      @if (loading()) {
        <p class="note">Loading…</p>
      } @else if (form(); as f) {
        @if (!saved()) {
          <p class="tb-note">
            Not set up yet — the Koraput rates are filled in as a starting point.
            @if (!f.allowDestinationStart) { <b>Change the vehicle prices to this trip's own Bhubaneswar prices</b> before switching it on. }
            Nothing changes on the website until you save with the switch on.
          </p>
        }

        <label class="tb-switch">
          <input type="checkbox" [(ngModel)]="f.isEnabled" (ngModelChange)="touch()" />
          <span>
            <b>Use "Customize your trip" for own-dates bookings</b>
            <small>Replaces the group-size package prices above on the trip page. Admin bookings from Bookings → Add booking still use those package prices.</small>
          </span>
        </label>

        <div class="tb-grid">
          <label class="tb-f">Destination (shown to customers)
            <input class="inp" maxlength="60" placeholder="Koraput" [(ngModel)]="f.destinationName" (ngModelChange)="touch()" />
          </label>
          <label class="tb-f">Shortest length
            <select class="inp" [(ngModel)]="f.minNights" (ngModelChange)="touch()">
              @for (n of supportedNights(); track n) { <option [ngValue]="n">{{ nightsLabel(n) }}</option> }
            </select>
          </label>
          <label class="tb-f">Longest length
            <select class="inp" [(ngModel)]="f.maxNights" (ngModelChange)="touch()">
              @for (n of supportedNights(); track n) { <option [ngValue]="n">{{ nightsLabel(n) }}</option> }
            </select>
          </label>
          <label class="tb-f">Smallest group
            <input class="inp" type="number" min="1" inputmode="numeric" [(ngModel)]="f.minPersons" (ngModelChange)="touch()" />
          </label>
        </div>

        <!-- Koraput only: people can join there directly. Every other trip starts from Bhubaneswar. -->
        <label class="tb-check" style="margin-top:12px">
          <input type="checkbox" [(ngModel)]="f.allowDestinationStart" (ngModelChange)="touch()" />
          Groups can also start at {{ f.destinationName || 'the destination' }} (asks "Where are you starting from?" — off = Bhubaneswar only)
        </label>

        <div class="tb-h">Train</div>
        <div class="tb-grid">
          <div class="tb-f">
            <label class="tb-f">Train ticket price (this route)
              <span class="tb-money"><input class="inp" type="number" min="0" inputmode="numeric" [(ngModel)]="f.trainTicketPrice" (ngModelChange)="touch()" /></span>
            </label>
            <label class="tb-check"><input type="checkbox" [(ngModel)]="f.trainTicketPerPerson" (ngModelChange)="touch()" /> Per traveller (off = one price for the group)</label>
          </div>
        </div>
        <label class="tb-check" style="margin-top:10px">
          <input type="checkbox" [(ngModel)]="f.addLocalVehicleWithTrain" (ngModelChange)="touch()" />
          Bhubaneswar by train: also charge the {{ f.destinationName || 'destination' }} local vehicle (off = train fare only, no vehicle)
        </label>

        <div class="tb-h">Vehicles for this trip</div>
        @for (v of f.vehicles; track $index; let i = $index) {
          <div class="tb-veh">
            <label class="tb-f">Vehicle
              <input class="inp" maxlength="60" placeholder="7 Seater" [(ngModel)]="v.name" (ngModelChange)="touch()" />
            </label>
            <label class="tb-f">Max travellers
              <input class="inp" type="number" min="1" inputmode="numeric" [(ngModel)]="v.maxPassengers" (ngModelChange)="touch()" />
            </label>
            <label class="tb-f tb-p">From Bhubaneswar
              <span class="tb-money"><input class="inp" type="number" min="1" inputmode="numeric" [(ngModel)]="v.priceFromBhubaneswar" (ngModelChange)="touch()" /></span>
            </label>
            <!-- Only charged when groups can start at the destination, or train adds the local vehicle. -->
            @if (f.allowDestinationStart || f.addLocalVehicleWithTrain) {
              <label class="tb-f tb-p">From {{ f.destinationName || 'destination' }}
                <span class="tb-money"><input class="inp" type="number" min="1" inputmode="numeric" [(ngModel)]="v.priceFromDestination" (ngModelChange)="touch()" /></span>
              </label>
            } @else {
              <span class="tb-p" aria-hidden="true"></span>
            }
            <button type="button" class="tb-x" [disabled]="f.vehicles.length <= 1" aria-label="Remove vehicle" (click)="removeVehicle(i)">×</button>
            <label class="tb-f tb-ex">Examples shown to customers (comma separated)
              <input class="inp" maxlength="200" placeholder="Toyota Innova, Scorpio" [(ngModel)]="v.examples" (ngModelChange)="touch()" />
            </label>
          </div>
        }
        <button type="button" class="addbtn" (click)="addVehicle()">+ Add vehicle</button>

        @if (errors().length > 0) {
          <ul class="tb-err" role="alert">
            @for (e of errors(); track e) { <li>{{ e }}</li> }
          </ul>
        }

        <div class="row" style="margin-top:12px">
          <button type="button" class="btn sm" [disabled]="saving()" (click)="save()">{{ saving() ? 'Saving…' : 'Save this trip' }}</button>
        </div>

        @if (rates(); as r) {
          <!-- One set of stay / food / agency prices for every trip — saving here changes all of them. -->
          <div class="tb-shared">
            <div class="tb-h">Stay, food &amp; service charge <span class="tb-tag">Same for every trip</span></div>
            <div class="tb-grid">
              <label class="tb-f">Stay / person / night
                <span class="tb-money"><input class="inp" type="number" min="0" inputmode="numeric" [(ngModel)]="r.stayPricePerPersonPerNight" (ngModelChange)="ratesErrors.set([])" /></span>
              </label>
              <label class="tb-f">Food / person / day
                <span class="tb-money"><input class="inp" type="number" min="0" inputmode="numeric" [(ngModel)]="r.foodPricePerPersonPerDay" (ngModelChange)="ratesErrors.set([])" /></span>
              </label>
              <label class="tb-f">Agency service charge / person
                <span class="tb-money"><input class="inp" type="number" min="0" inputmode="numeric" [(ngModel)]="r.agencyChargePerPerson" (ngModelChange)="ratesErrors.set([])" /></span>
              </label>
            </div>
            <p class="note" style="margin-top:8px">
              Both per traveller: stay = travellers × rate × nights, food = travellers × rate × days.
              The total is split equally and rounded up to the rupee.
            </p>
            @if (ratesErrors().length > 0) {
              <ul class="tb-err" role="alert">
                @for (e of ratesErrors(); track e) { <li>{{ e }}</li> }
              </ul>
            }
            <div class="row" style="margin-top:10px">
              <button type="button" class="btn sm soft" [disabled]="savingRates()" (click)="saveRates()">{{ savingRates() ? 'Saving…' : 'Save for all trips' }}</button>
            </div>
          </div>
        }
      }
    </div>
  `,
})
export class TripCustomBuilderComponent implements OnInit {
  readonly tripId = input.required<number>();

  private readonly builderApi = inject(AdminCustomBuilderService);
  private readonly toast = inject(ToastService);

  readonly nightsLabel = nightsLabel;
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly saved = signal(false);
  readonly form = signal<CustomBuilderSettings | null>(null);
  readonly supportedNights = signal<number[]>([1, 2, 3]);
  readonly errors = signal<string[]>([]);
  /** The stay / food / agency rates every trip shares (edited and saved on their own). */
  readonly rates = signal<CustomTripRates | null>(null);
  readonly savingRates = signal(false);
  readonly ratesErrors = signal<string[]>([]);

  ngOnInit(): void {
    this.builderApi.get(this.tripId()).subscribe({
      next: (b) => {
        this.saved.set(b.isSaved);
        this.supportedNights.set(b.supportedNights);
        this.form.set(toForm(b));
        this.rates.set({
          agencyChargePerPerson: b.rates.agencyChargePerPerson,
          stayPricePerPersonPerNight: b.rates.stayPricePerPersonPerNight,
          foodPricePerPersonPerDay: b.rates.foodPricePerPersonPerDay,
        });
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.errors.set(['Could not load the customize-your-trip rates.']);
      },
    });
  }

  touch(): void {
    this.errors.set([]);
  }

  addVehicle(): void {
    const f = this.form()!;
    const biggest = Math.max(0, ...f.vehicles.map((v) => +v.maxPassengers || 0));
    f.vehicles.push({ name: '', maxPassengers: biggest + 4, examples: null, priceFromBhubaneswar: 0, priceFromDestination: 0 });
    this.form.set({ ...f });
    this.touch();
  }

  removeVehicle(index: number): void {
    const f = this.form()!;
    f.vehicles.splice(index, 1);
    this.form.set({ ...f });
    this.touch();
  }

  save(): void {
    const f = this.form();
    if (!f || this.saving()) return;
    this.saving.set(true);
    this.errors.set([]);
    const num = (x: unknown) => Number(x) || 0;
    const request: CustomBuilderSettings = {
      ...f,
      minNights: num(f.minNights),
      maxNights: num(f.maxNights),
      minPersons: Math.trunc(num(f.minPersons)),
      trainTicketPrice: num(f.trainTicketPrice),
      vehicles: f.vehicles.map(
        (v): AdminCustomVehicle => ({
          name: (v.name ?? '').trim(),
          maxPassengers: Math.trunc(num(v.maxPassengers)),
          examples: v.examples?.trim() || null,
          priceFromBhubaneswar: num(v.priceFromBhubaneswar),
          priceFromDestination: num(v.priceFromDestination),
        }),
      ),
    };

    this.builderApi.save(this.tripId(), request).subscribe({
      next: (b) => {
        this.saving.set(false);
        this.saved.set(true);
        this.form.set(toForm(b));
        this.toast.success(b.isEnabled ? 'Saved — customers now build their own trip.' : 'Saved (switched off — package prices are used).');
      },
      error: (err) => {
        this.saving.set(false);
        this.errors.set(err?.error?.errors?.length ? err.error.errors : [err?.error?.message || 'Could not save. Please try again.']);
      },
    });
  }

  /** Stay / food / agency — one set for every trip, so this changes all of them. */
  saveRates(): void {
    const r = this.rates();
    if (!r || this.savingRates()) return;
    this.savingRates.set(true);
    this.ratesErrors.set([]);
    const num = (x: unknown) => Number(x) || 0;
    this.builderApi
      .saveRates({
        agencyChargePerPerson: num(r.agencyChargePerPerson),
        stayPricePerPersonPerNight: num(r.stayPricePerPersonPerNight),
        foodPricePerPersonPerDay: num(r.foodPricePerPersonPerDay),
      })
      .subscribe({
        next: (saved) => {
          this.savingRates.set(false);
          this.rates.set(saved);
          this.toast.success('Stay and food prices saved for every trip.');
        },
        error: (err) => {
          this.savingRates.set(false);
          this.ratesErrors.set(err?.error?.errors?.length ? err.error.errors : [err?.error?.message || 'Could not save. Please try again.']);
        },
      });
  }
}
