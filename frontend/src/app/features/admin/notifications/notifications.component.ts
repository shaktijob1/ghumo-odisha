import { CommonModule } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { ApiResponse } from '../../../core/models/api-response.model';
import { AdminTripListItem } from '../../../core/models/trip.model';
import { TripStatus } from '../../../core/models/enums.model';
import { AdminTripService } from '../../../core/services/admin-trip.service';
import { ToastService } from '../../../core/services/toast.service';
import { StatePanelComponent } from '../../../shared/components/state-panel.component';
import { tripPath } from '../../../shared/utils/trip-path';

interface SentNotification {
  pushNotificationId: number;
  title: string;
  body: string;
  url: string | null;
  recipients: number;
  delivered: number;
  failed: number;
  sentAt: string;
}

interface PushSummary {
  configured: boolean;
  subscribers: number;
  recent: SentNotification[];
}

/**
 * Admin → Notifications: a browser notification to everyone who tapped "Turn on" for trip alerts —
 * a new trip, a price drop, or any message. Tapping it opens the page you link.
 */
@Component({
  selector: 'app-notifications',
  standalone: true,
  imports: [CommonModule, FormsModule, StatePanelComponent],
  styles: `
    .nt-grid { display: grid; grid-template-columns: minmax(0, 1.4fr) minmax(0, 1fr); gap: 16px; align-items: start; }
    .nt-quick { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-bottom: 12px; }
    .nt-quick .inp { width: auto; min-width: 220px; }
    .nt-preview { display: flex; gap: 12px; padding: 14px; border: 1px solid var(--line); border-radius: var(--radius-card); background: #fff; box-shadow: 0 8px 22px rgba(15, 20, 22, .08); }
    .nt-preview img { width: 40px; height: 40px; border-radius: 10px; }
    .nt-preview b { display: block; font-size: 14px; }
    .nt-preview span { display: block; font-size: 12.5px; color: var(--muted); margin-top: 2px; }
    .nt-count { font-size: 30px; font-weight: 700; color: var(--accent); }
    .nt-hist { border-top: 1px solid var(--line); padding: 10px 0; }
    .nt-hist b { font-size: 13px; }
    @media (max-width: 900px) { .nt-grid { grid-template-columns: 1fr; } }
  `,
  template: `
    <div class="ahead">
      <div>
        <h2>Notifications</h2>
        <div class="sub">Browser alerts to visitors who turned on "Get alerts for new trips"</div>
      </div>
    </div>

    @switch (state()) {
      @case ('loading') { <app-state-panel kind="loading"></app-state-panel> }
      @case ('error') { <app-state-panel kind="error" message="Could not load notifications."></app-state-panel> }
      @case ('ready') {
        @let s = summary()!;
        @if (!s.configured) {
          <div class="errorbox" style="margin-bottom:14px">Browser notifications aren't set up on the server yet — add the WebPush keys (see the README) and restart the API.</div>
        }
        <div class="nt-grid">
          <div class="formsec" style="margin:0">
            <h4>Send a notification</h4>
            <div class="sub">Goes to every subscribed browser at once — check the text before sending.</div>

            <div class="nt-quick">
              <select class="inp" [(ngModel)]="tripId" aria-label="Trip">
                <option [ngValue]="null">Quick fill from a trip…</option>
                @for (t of trips(); track t.tripId) { <option [ngValue]="t.tripId">{{ t.title }}</option> }
              </select>
              <button type="button" class="btn sm ghost" [disabled]="!tripId" (click)="fill('new')">New trip</button>
              <button type="button" class="btn sm ghost" [disabled]="!tripId" (click)="fill('price')">Price update</button>
              <button type="button" class="btn sm ghost" [disabled]="!tripId" (click)="fill('offer')">Offer</button>
            </div>

            <label class="fld"><span class="lbl">Title ({{ title.length }}/80)</span><input class="inp" maxlength="80" [(ngModel)]="title" placeholder="New trip: Daringbadi" /></label>
            <label class="fld"><span class="lbl">Message ({{ body.length }}/250)</span><textarea class="inp" rows="3" maxlength="250" [(ngModel)]="body" placeholder="2 days in the Kashmir of Odisha from ₹4,999. Book your seat for ₹499."></textarea></label>
            <label class="fld"><span class="lbl">Opens this page</span><input class="inp" maxlength="300" [(ngModel)]="url" placeholder="/trips/2-daringbadi (empty = home page)" /></label>

            @if (error()) { <div class="errorbox">{{ error() }}</div> }
            <button type="button" class="btn" [disabled]="sending() || !s.configured || s.subscribers === 0" (click)="send(s.subscribers)">
              {{ sending() ? 'Sending…' : 'Send to ' + s.subscribers + ' browser' + (s.subscribers === 1 ? '' : 's') }}
            </button>
          </div>

          <div>
            <div class="panel" style="margin-bottom:14px">
              <div class="sub">Subscribed browsers</div>
              <div class="nt-count">{{ s.subscribers }}</div>
              <p class="note">Visitors see a small "Get alerts for new trips" card on the website and tap Turn on.</p>
            </div>
            <div class="panel" style="margin-bottom:14px">
              <div class="sub" style="margin-bottom:8px">Preview</div>
              <div class="nt-preview">
                <img src="/favicon.png" alt="" />
                <div><b>{{ title || 'Title' }}</b><span>{{ body || 'Your message' }}</span></div>
              </div>
            </div>
            <div class="panel">
              <h4>Sent</h4>
              @for (n of s.recent; track n.pushNotificationId) {
                <div class="nt-hist">
                  <b>{{ n.title }}</b>
                  <div class="note">{{ n.body }}</div>
                  <div class="note">{{ n.sentAt | date:'d MMM y, h:mm a' }} · delivered to {{ n.delivered }} of {{ n.recipients }}@if (n.url) { · {{ n.url }} }</div>
                </div>
              } @empty {
                <p class="note">Nothing sent yet.</p>
              }
            </div>
          </div>
        </div>
      }
    }
  `,
})
export class NotificationsComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly tripsApi = inject(AdminTripService);
  private readonly toast = inject(ToastService);
  private readonly base = `${environment.apiUrl}/admin/notifications`;

  readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  readonly summary = signal<PushSummary | null>(null);
  readonly trips = signal<AdminTripListItem[]>([]);
  readonly sending = signal(false);
  readonly error = signal<string | null>(null);

  tripId: number | null = null;
  title = '';
  body = '';
  url = '';

  ngOnInit(): void {
    this.load();
    this.tripsApi.getTrips(1, 100, undefined, TripStatus.Active).subscribe({ next: (r) => this.trips.set(r.items), error: () => undefined });
  }

  load(): void {
    this.http.get<ApiResponse<PushSummary>>(this.base).pipe(map((r) => r.data!)).subscribe({
      next: (s) => {
        this.summary.set(s);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }

  /** Writes a ready-made message for the chosen trip (edit it before sending). */
  fill(kind: 'new' | 'price' | 'offer'): void {
    const t = this.trips().find((x) => x.tripId === this.tripId);
    if (!t) return;
    const price = `₹${t.amountPerPerson.toLocaleString('en-IN')}`;
    this.url = tripPath(t.tripId, t.title);
    if (kind === 'new') {
      this.title = `New trip: ${t.title}`;
      this.body = `${t.title} is now open for booking — from ${price} per person. Book your seat for just ₹499.`;
    } else if (kind === 'price') {
      this.title = `Price update: ${t.title}`;
      this.body = `${t.title} is now ${price} per person. Seats are limited — book yours today.`;
    } else {
      this.title = `Offer on ${t.title}`;
      this.body = `A special offer on ${t.title} — from ${price} per person. Tap to see the dates.`;
    }
  }

  send(subscribers: number): void {
    this.error.set(null);
    if (!this.title.trim() || !this.body.trim()) {
      this.error.set('Enter a title and a message.');
      return;
    }
    if (!confirm(`Send this notification to ${subscribers} browser(s)?`)) return;
    this.sending.set(true);
    this.http.post<ApiResponse<SentNotification>>(this.base, { title: this.title, body: this.body, url: this.url.trim() || null }).subscribe({
      next: (r) => {
        this.sending.set(false);
        this.toast.success(r.message || 'Notification sent.');
        this.title = '';
        this.body = '';
        this.url = '';
        this.tripId = null;
        this.load();
      },
      error: (err: HttpErrorResponse) => {
        this.sending.set(false);
        this.error.set(err?.error?.errors?.[0] ?? err?.error?.message ?? 'Could not send the notification.');
      },
    });
  }
}
