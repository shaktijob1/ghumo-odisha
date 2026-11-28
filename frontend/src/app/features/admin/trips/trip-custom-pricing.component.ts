import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CustomPriceBand } from '../../../core/models/custom-dates.model';
import { AdminTripService } from '../../../core/services/admin-trip.service';
import { ToastService } from '../../../core/services/toast.service';
import { customPriceWarnings } from '../../../shared/utils/custom-pricing';

interface LengthRow {
  nights: number;
  offered: boolean;
  bands: CustomPriceBand[];
}

const label = (nights: number) => `${nights} Night${nights === 1 ? '' : 's'} / ${nights + 1} Days`;

/** A new length starts with the two standard group sizes (2–6, 7–12), prices to fill in. */
const defaultBands = (): CustomPriceBand[] => [
  { minPersons: 2, maxPersons: 6, totalPrice: 0 },
  { minPersons: 7, maxPersons: 12, totalPrice: 0 },
];

/**
 * Admin → Edit trip → "Choose your own dates": which lengths the trip offers and, for each, the TOTAL
 * package price per group-size band. Customers pay that total split equally (rounded up to the rupee).
 * The API validates and stores it; bookings are always priced from what's saved here.
 */
@Component({
  selector: 'app-trip-custom-pricing',
  standalone: true,
  imports: [CommonModule, FormsModule],
  styles: `
    .cp-len { border: 1px solid var(--line); border-radius: var(--radius-card); padding: 12px 14px; margin-bottom: 10px; background: #fff; }
    .cp-len.off { background: var(--canvas); }
    .cp-head { display: flex; align-items: center; gap: 10px; font-weight: 600; font-size: 14px; cursor: pointer; }
    .cp-head input { width: 18px; height: 18px; accent-color: var(--accent); }
    .cp-band { display: grid; grid-template-columns: 74px 14px 74px minmax(0, 1fr) auto; gap: 8px; align-items: center; margin-top: 10px; }
    .cp-band .inp { min-width: 0; }
    .cp-dash { text-align: center; color: var(--muted); }
    .cp-total { position: relative; }
    .cp-total .inp { padding-left: 24px; }
    .cp-total::before { content: '₹'; position: absolute; left: 10px; top: 50%; transform: translateY(-50%); color: var(--muted); font-size: 13px; }
    .cp-x { border: 1px solid var(--line); background: #fff; border-radius: 10px; width: 34px; height: 34px; cursor: pointer; color: var(--danger); font-size: 16px; }
    .cp-pp { grid-column: 1 / -1; margin: -2px 2px 0; font-size: 11.5px; color: var(--muted); }
    .cp-cols { display: grid; grid-template-columns: 74px 14px 74px minmax(0, 1fr) 34px; gap: 8px; margin-top: 10px; font-size: 11px; font-weight: 600; color: var(--muted); }
    .cp-warn { display: flex; gap: 8px; margin: 10px 0 0; padding: 10px 12px; border-radius: var(--radius-control); background: var(--wait-bg); color: var(--wait); font-size: 12.5px; line-height: 1.5; }
    .cp-err { margin: 10px 0 0; padding: 10px 12px; border-radius: var(--radius-control); background: var(--danger-bg); color: var(--danger); font-size: 12.5px; }
    .cp-err li { margin-left: 16px; }
    .cp-overnight { display: flex; align-items: flex-start; gap: 10px; margin: 4px 0 12px; padding: 12px 14px; border: 1px solid #D3EBE2; border-radius: var(--radius-card); background: var(--accent-soft); cursor: pointer; }
    .cp-overnight input { width: 18px; height: 18px; margin-top: 2px; accent-color: var(--accent); flex-shrink: 0; }
    .cp-overnight b { display: block; font-size: 13.5px; }
    .cp-overnight small { display: block; font-size: 12px; color: var(--muted); line-height: 1.5; }
    @media (max-width: 640px) {
      .cp-band, .cp-cols { grid-template-columns: 58px 10px 58px minmax(0, 1fr) 34px; gap: 6px; }
    }
  `,
  template: `
    <div class="formsec">
      <h4>Choose your own dates</h4>
      <div class="sub">
        Let a private group pick its own start date (at least 3 days ahead, from Bhubaneswar). For each length, set the
        <b>total package price</b> for each group size — it's split equally, rounded up to the rupee. Leave every length unticked to hide the option.
      </div>

      @if (loading()) {
        <p class="note">Loading…</p>
      } @else {
        <!-- Night bus both ways: the customer picks the night they leave; the road nights aren't counted. -->
        <label class="cp-overnight">
          <input type="checkbox" [ngModel]="overnightTravel()" (ngModelChange)="overnightTravel.set($event); touch()" />
          <span>
            <b>First and last nights are travel nights</b>
            <small>Leave Bhubaneswar at night, travel overnight, and come back overnight. Those two nights aren't counted —
              e.g. 1 Night / 2 Days leaving the night of 10 Dec runs 10 → 13 Dec (trip days 11 &amp; 12).</small>
          </span>
        </label>

        @for (row of rows(); track row.nights) {
          <div class="cp-len" [class.off]="!row.offered">
            <label class="cp-head">
              <input type="checkbox" [(ngModel)]="row.offered" (ngModelChange)="touch()" />
              {{ label(row.nights) }}
            </label>
            @if (row.offered) {
              <div class="cp-cols" aria-hidden="true"><span>From</span><span></span><span>To</span><span>Total package price</span><span></span></div>
              @for (b of row.bands; track $index; let i = $index) {
                <div class="cp-band">
                  <input class="inp" type="number" min="1" inputmode="numeric" [(ngModel)]="b.minPersons" (ngModelChange)="touch()" [attr.aria-label]="label(row.nights) + ' band ' + (i + 1) + ' from persons'" />
                  <span class="cp-dash">–</span>
                  <input class="inp" type="number" min="1" inputmode="numeric" [(ngModel)]="b.maxPersons" (ngModelChange)="touch()" [attr.aria-label]="label(row.nights) + ' band ' + (i + 1) + ' to persons'" />
                  <span class="cp-total"><input class="inp" type="number" min="1" inputmode="numeric" placeholder="40000" [(ngModel)]="b.totalPrice" (ngModelChange)="touch()" [attr.aria-label]="label(row.nights) + ' band ' + (i + 1) + ' total price'" /></span>
                  <button type="button" class="cp-x" [disabled]="row.bands.length <= 1" aria-label="Remove band" (click)="removeBand(row, i)">×</button>
                  @if (b.totalPrice > 0 && b.minPersons > 0 && b.maxPersons >= b.minPersons) {
                    <p class="cp-pp">
                      {{ b.minPersons }} persons: ₹{{ perPerson(b.totalPrice, b.minPersons) | number:'1.0-0' }} each ·
                      {{ b.maxPersons }} persons: ₹{{ perPerson(b.totalPrice, b.maxPersons) | number:'1.0-0' }} each
                    </p>
                  }
                </div>
              }
              <button type="button" class="addbtn" style="margin-top:10px" (click)="addBand(row)">+ Add group size</button>
            }
          </div>
        }

        @for (w of warnings(); track w) {
          <p class="cp-warn" role="status"><span aria-hidden="true">⚠</span><span>{{ w }}</span></p>
        }

        @if (errors().length > 0) {
          <ul class="cp-err" role="alert">
            @for (e of errors(); track e) { <li>{{ e }}</li> }
          </ul>
        }

        <div class="row" style="margin-top:12px">
          <button type="button" class="btn sm" [disabled]="saving()" (click)="save()">{{ saving() ? 'Saving…' : 'Save custom dates pricing' }}</button>
        </div>
      }
    </div>
  `,
})
export class TripCustomPricingComponent implements OnInit {
  readonly tripId = input.required<number>();

  private readonly trips = inject(AdminTripService);
  private readonly toast = inject(ToastService);

  readonly label = label;
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly rows = signal<LengthRow[]>([]);
  readonly errors = signal<string[]>([]);
  /** First and last nights spent travelling (not counted as trip nights). */
  readonly overnightTravel = signal(false);
  /** Bumped on every edit so the live warnings recompute (the rows are edited in place by ngModel). */
  private readonly version = signal(0);

  /** Same rule as the API: a bigger group paying more per person than the band below it. */
  readonly warnings = computed(() => {
    this.version();
    return this.rows()
      .filter((r) => r.offered)
      .flatMap((r) => customPriceWarnings(r.bands.map((b) => ({ ...b, minPersons: +b.minPersons, maxPersons: +b.maxPersons, totalPrice: +b.totalPrice })), label(r.nights)));
  });

  ngOnInit(): void {
    this.trips.getCustomPricing(this.tripId()).subscribe({
      next: (p) => {
        this.rows.set(
          p.supportedNights.map((nights) => {
            const saved = p.durations.find((d) => d.nights === nights);
            return { nights, offered: !!saved, bands: saved ? saved.bands.map((b) => ({ ...b })) : defaultBands() };
          }),
        );
        this.overnightTravel.set(p.overnightTravel);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.errors.set(['Could not load the custom dates pricing.']);
      },
    });
  }

  perPerson(total: number, persons: number): number {
    return Math.ceil(+total / +persons);
  }

  touch(): void {
    this.errors.set([]);
    this.version.update((v) => v + 1);
  }

  addBand(row: LengthRow): void {
    const last = row.bands.at(-1);
    const from = last ? +last.maxPersons + 1 : 2;
    row.bands.push({ minPersons: from, maxPersons: from + 5, totalPrice: 0 });
    this.rows.set([...this.rows()]);
    this.touch();
  }

  removeBand(row: LengthRow, index: number): void {
    row.bands.splice(index, 1);
    this.rows.set([...this.rows()]);
    this.touch();
  }

  save(): void {
    if (this.saving()) return;
    this.saving.set(true);
    this.errors.set([]);
    const durations = this.rows()
      .filter((r) => r.offered)
      .map((r) => ({
        nights: r.nights,
        bands: r.bands.map((b) => ({ minPersons: Math.trunc(+b.minPersons), maxPersons: Math.trunc(+b.maxPersons), totalPrice: +b.totalPrice })),
      }));

    this.trips.saveCustomPricing(this.tripId(), { durations, overnightTravel: this.overnightTravel() }).subscribe({
      next: (p) => {
        this.saving.set(false);
        this.toast.success(durations.length ? 'Custom dates pricing saved.' : 'Custom dates switched off for this trip.');
        if (p.warnings.length) this.toast.info('Saved — but check the price warning below.');
      },
      error: (err) => {
        this.saving.set(false);
        this.errors.set(err?.error?.errors?.length ? err.error.errors : [err?.error?.message || 'Could not save. Please try again.']);
      },
    });
  }
}
