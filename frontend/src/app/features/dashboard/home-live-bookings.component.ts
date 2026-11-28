import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse } from '../../core/models/api-response.model';
import { tripPath } from '../../shared/utils/trip-path';

interface RecentBooking {
  /** First name + last initial ("Priya S.") — the API never sends more. */
  name: string;
  city: string | null;
  tripId: number;
  tripTitle: string;
  persons: number;
  bookedAt: string;
}

interface SocialProof {
  totalTravellers: number;
  travellersThisMonth: number;
  tripsRun: number;
  recent: RecentBooking[];
}

/**
 * Home page "live" strip: how many travellers have booked, and a rotating line of the latest
 * bookings ("Priya S. from Bhubaneswar booked Daringbadi · 3 travellers · 12 min ago").
 * Real numbers from the API, refreshed every minute; hidden until there's something to show.
 */
@Component({
  selector: 'app-home-live-bookings',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    @if (data(); as d) {
      @if (d.totalTravellers > 0 || d.recent.length > 0) {
        <section class="lb" aria-label="Live bookings">
          <div class="container lb-in">
            <div class="lb-stats">
              <div class="lb-stat">
                <b>{{ d.totalTravellers | number }}</b>
                <span>travellers booked with us</span>
              </div>
              @if (d.travellersThisMonth > 0) {
                <div class="lb-stat">
                  <b>{{ d.travellersThisMonth | number }}</b>
                  <span>booked this month</span>
                </div>
              }
              @if (d.tripsRun > 0) {
                <div class="lb-stat">
                  <b>{{ d.tripsRun | number }}</b>
                  <span>trips completed</span>
                </div>
              }
            </div>

            @if (current(); as r) {
              <a class="lb-live" [routerLink]="tripLink(r)" aria-live="polite">
                <span class="lb-dot" aria-hidden="true"></span>
                <span class="lb-tag">Live</span>
                <span class="lb-txt">
                  <b>{{ r.name }}</b>@if (r.city) { from {{ r.city }} } booked <b>{{ r.tripTitle }}</b>
                  · {{ r.persons }} {{ r.persons === 1 ? 'traveller' : 'travellers' }}
                  <small>{{ ago(r.bookedAt) }}</small>
                </span>
              </a>
            }
          </div>
        </section>
      }
    }
  `,
  styles: `
    .lb { padding: 14px 0 4px; }
    .lb-in { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 14px; }
    .lb-stats { display: flex; flex-wrap: wrap; gap: 10px; }
    .lb-stat { display: flex; align-items: baseline; gap: 6px; padding: 9px 14px; border: 1px solid var(--line); border-radius: var(--radius-pill); background: #fff; }
    .lb-stat b { font-size: 17px; font-weight: 700; color: var(--accent); }
    .lb-stat span { font-size: 12.5px; color: var(--muted); }
    .lb-live { display: flex; align-items: center; gap: 10px; min-width: 0; max-width: 100%; padding: 9px 14px; border: 1px solid #D3EBE2; border-radius: var(--radius-pill); background: var(--accent-soft); color: var(--ink); text-decoration: none; animation: lb-in .4s ease-out; }
    .lb-live:hover { border-color: var(--accent); }
    .lb-dot { position: relative; flex-shrink: 0; width: 9px; height: 9px; border-radius: 50%; background: #1FB36B; }
    .lb-dot::after { content: ''; position: absolute; inset: 0; border-radius: inherit; background: #1FB36B; animation: lb-ping 1.6s ease-out infinite; }
    .lb-tag { flex-shrink: 0; font-size: 10.5px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; color: #138A55; }
    .lb-txt { min-width: 0; font-size: 13px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .lb-txt small { margin-left: 6px; font-size: 11.5px; color: var(--muted); }
    @keyframes lb-ping { 0% { transform: scale(1); opacity: .7; } 80%, 100% { transform: scale(2.6); opacity: 0; } }
    @keyframes lb-in { from { opacity: 0; transform: translateY(4px); } to { opacity: 1; transform: none; } }
    @media (prefers-reduced-motion: reduce) { .lb-dot::after, .lb-live { animation: none; } }
    @media (max-width: 640px) {
      .lb-in { flex-direction: column; align-items: stretch; }
      .lb-stats { justify-content: center; flex-wrap: nowrap; gap: 6px; }
      .lb-stat { padding: 7px 10px; gap: 4px; }
      .lb-stat b { font-size: 15px; }
      .lb-stat span { font-size: 11px; }
      .lb-txt { white-space: normal; }
    }
  `,
})
export class HomeLiveBookingsComponent implements OnInit, OnDestroy {
  private readonly http = inject(HttpClient);
  readonly data = signal<SocialProof | null>(null);
  private readonly index = signal(0);
  /** Re-renders the "12 min ago" text as time passes. */
  private readonly now = signal(Date.now());
  private refreshTimer?: ReturnType<typeof setInterval>;
  private rotateTimer?: ReturnType<typeof setInterval>;

  readonly current = computed(() => {
    const recent = this.data()?.recent ?? [];
    return recent.length ? recent[this.index() % recent.length] : null;
  });

  ngOnInit(): void {
    this.load();
    this.refreshTimer = setInterval(() => this.load(), 60_000);
    this.rotateTimer = setInterval(() => {
      this.index.update((i) => i + 1);
      this.now.set(Date.now());
    }, 5_000);
  }

  ngOnDestroy(): void {
    if (this.refreshTimer) clearInterval(this.refreshTimer);
    if (this.rotateTimer) clearInterval(this.rotateTimer);
  }

  private load(): void {
    this.http
      .get<ApiResponse<SocialProof>>(`${environment.apiUrl}/social-proof`)
      .pipe(map((r) => r.data!))
      .subscribe({ next: (d) => this.data.set(d), error: () => undefined });
  }

  tripLink(r: RecentBooking): string {
    return tripPath(r.tripId, r.tripTitle);
  }

  ago(iso: string): string {
    const minutes = Math.max(0, Math.floor((this.now() - Date.parse(iso)) / 60_000));
    if (minutes < 1) return 'just now';
    if (minutes < 60) return `${minutes} min ago`;
    const hours = Math.floor(minutes / 60);
    if (hours < 24) return `${hours} hr${hours === 1 ? '' : 's'} ago`;
    const days = Math.floor(hours / 24);
    return `${days} day${days === 1 ? '' : 's'} ago`;
  }
}
