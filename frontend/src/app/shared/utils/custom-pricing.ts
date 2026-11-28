import { CustomPriceBand } from '../../core/models/custom-dates.model';

export interface CustomQuote {
  persons: number;
  perPerson: number;
  total: number;
  packageTotal: number;
  band: CustomPriceBand;
  payNow: number;
  balance: number;
}

/**
 * Same formula as CustomDatePricing.Quote on the API — for the live summary only; the API recomputes
 * the price of every booking from its own stored bands.
 *   per person = ceil(band total ÷ persons), total = per person × persons,
 *   pay now = booking amount × persons (never above the total), balance = total − pay now.
 * Returns an error message instead when no band covers the group.
 */
export function customQuote(bands: CustomPriceBand[], persons: number, advancePerPerson: number): CustomQuote | { error: string } {
  if (bands.length === 0) return { error: 'Custom dates aren’t available for this trip length.' };
  const min = Math.min(...bands.map((b) => b.minPersons));
  const max = Math.max(...bands.map((b) => b.maxPersons));
  if (persons < min || persons > max) {
    return {
      error: persons < min
        ? `A private trip needs at least ${min} travellers.`
        : 'For a larger group, please message us on WhatsApp and we’ll plan it with you.',
    };
  }
  const band = bands.find((b) => persons >= b.minPersons && persons <= b.maxPersons);
  if (!band) return { error: `There’s no custom-dates price for a group of ${persons} yet. Please contact us.` };

  const perPerson = Math.ceil(band.totalPrice / persons);
  const total = perPerson * persons;
  const payNow = Math.min(advancePerPerson * persons, total);
  return { persons, perPerson, total, packageTotal: band.totalPrice, band, payNow, balance: total - payNow };
}

/**
 * Admin warning, same rule as CustomDatePricing.Warnings: a bigger group paying MORE per person than
 * the largest group of the band below (e.g. 7–12 total ÷ 7 above 2–6 total ÷ 6).
 */
export function customPriceWarnings(bands: CustomPriceBand[], label: string): string[] {
  const sorted = [...bands].filter((b) => b.minPersons > 0 && b.maxPersons > 0 && b.totalPrice > 0).sort((a, b) => a.minPersons - b.minPersons);
  const out: string[] = [];
  for (let i = 1; i < sorted.length; i++) {
    const lower = sorted[i - 1];
    const upper = sorted[i];
    if (upper.totalPrice / upper.minPersons > lower.totalPrice / lower.maxPersons) {
      out.push(
        `${label}: a group of ${upper.minPersons} pays ₹${Math.ceil(upper.totalPrice / upper.minPersons).toLocaleString('en-IN')} each, ` +
          `more than a group of ${lower.maxPersons} (₹${Math.ceil(lower.totalPrice / lower.maxPersons).toLocaleString('en-IN')} each) — ` +
          `the price per person goes UP when the group grows from ${lower.maxPersons} to ${upper.minPersons}.`,
      );
    }
  }
  return out;
}

/** "2026-12-05" + 2 nights → "2026-12-07" (calendar dates, no time zone shifts). */
export function addNights(isoDate: string, nights: number): string {
  const [y, m, d] = isoDate.split('-').map(Number);
  const date = new Date(Date.UTC(y, m - 1, d + nights));
  return date.toISOString().slice(0, 10);
}
