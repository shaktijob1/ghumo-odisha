import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse } from '../models/api-response.model';

const DISMISSED_KEY = 'go_push_prompt_dismissed';

/**
 * Browser notifications for customers ("Get alerts for new trips and price drops"). The browser asks
 * permission only after the visitor taps "Turn on"; the subscription goes to the API, which sends
 * what the admin writes in Admin → Notifications.
 */
@Injectable({ providedIn: 'root' })
export class PushService {
  private readonly http = inject(HttpClient);
  private publicKey: string | null | undefined;

  /** "on" once this browser is subscribed. */
  readonly status = signal<'unsupported' | 'off' | 'on' | 'blocked'>(this.initialStatus());

  get supported(): boolean {
    return typeof window !== 'undefined' && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
  }

  /** Whether to offer the "Turn on" card: supported, not asked yet, and not dismissed recently. */
  async shouldOffer(): Promise<boolean> {
    if (!this.supported || Notification.permission !== 'default' || this.dismissedRecently()) return false;
    return !!(await this.getPublicKey());
  }

  /** Already allowed in an earlier visit: make sure the server still has this browser (quietly). */
  async refreshIfAllowed(): Promise<void> {
    if (!this.supported || Notification.permission !== 'granted') return;
    try {
      await this.subscribe();
    } catch {
      // Best effort — the visitor can still turn it on again.
    }
  }

  /** Asks the browser for permission (must run from a tap) and registers this browser with the API. */
  async enable(): Promise<boolean> {
    if (!this.supported) return false;
    const permission = await Notification.requestPermission();
    if (permission !== 'granted') {
      this.status.set(permission === 'denied' ? 'blocked' : 'off');
      return false;
    }
    await this.subscribe();
    return true;
  }

  dismiss(): void {
    try {
      localStorage.setItem(DISMISSED_KEY, String(Date.now()));
    } catch {
      // Private mode / storage blocked — the card just shows again next visit.
    }
  }

  private async subscribe(): Promise<void> {
    const key = await this.getPublicKey();
    if (!key) return;
    const registration = await navigator.serviceWorker.register('/push-sw.js');
    await navigator.serviceWorker.ready;
    const subscription =
      (await registration.pushManager.getSubscription()) ??
      (await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: this.toKey(key) }));
    const json = subscription.toJSON();
    await firstValueFrom(
      this.http.post(`${environment.apiUrl}/push/subscribe`, { endpoint: json.endpoint, p256dh: json.keys?.['p256dh'], auth: json.keys?.['auth'] }),
    );
    this.status.set('on');
  }

  private async getPublicKey(): Promise<string | null> {
    if (this.publicKey === undefined) {
      try {
        this.publicKey = await firstValueFrom(
          this.http.get<ApiResponse<{ publicKey: string | null }>>(`${environment.apiUrl}/push/public-key`).pipe(map((r) => r.data?.publicKey ?? null)),
        );
      } catch {
        this.publicKey = null;
      }
    }
    return this.publicKey;
  }

  /** "Not now" keeps the card away for two weeks. */
  private dismissedRecently(): boolean {
    try {
      const at = Number(localStorage.getItem(DISMISSED_KEY));
      return !!at && Date.now() - at < 14 * 24 * 60 * 60 * 1000;
    } catch {
      return false;
    }
  }

  private initialStatus(): 'unsupported' | 'off' | 'on' | 'blocked' {
    if (!this.supported) return 'unsupported';
    return Notification.permission === 'granted' ? 'on' : Notification.permission === 'denied' ? 'blocked' : 'off';
  }

  /** The VAPID public key (base64url) as the bytes the browser expects. */
  private toKey(base64Url: string): ArrayBuffer {
    const padded = (base64Url + '='.repeat((4 - (base64Url.length % 4)) % 4)).replace(/-/g, '+').replace(/_/g, '/');
    const raw = atob(padded);
    const bytes = new Uint8Array(new ArrayBuffer(raw.length));
    for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
    return bytes.buffer;
  }
}
