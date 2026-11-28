import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { PushService } from '../../core/services/push.service';

/**
 * "Get alerts for new trips and price drops" — a small card a few seconds into the visit. The
 * browser's own permission prompt only appears after "Turn on" is tapped; "Not now" hides the card
 * for two weeks.
 */
@Component({
  selector: 'app-push-prompt',
  standalone: true,
  template: `
    @if (visible()) {
      <div class="pushp" role="dialog" aria-label="Trip alerts">
        <span class="pushp-ic" aria-hidden="true">
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M6 8a6 6 0 1 1 12 0c0 7 3 9 3 9H3s3-2 3-9"></path><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"></path></svg>
        </span>
        <div class="pushp-txt">
          <b>Get alerts for new trips</b>
          <small>New departures, price drops and offers — straight to this browser.</small>
          <div class="pushp-actions">
            <button type="button" class="pushp-on" [disabled]="busy()" (click)="turnOn()">{{ busy() ? 'Turning on…' : 'Turn on' }}</button>
            <button type="button" class="pushp-later" (click)="later()">Not now</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .pushp { position: fixed; left: 20px; bottom: 24px; z-index: 45; display: flex; gap: 12px; width: 340px; padding: 14px 16px; border: 1px solid var(--line); border-radius: var(--radius-card); background: #fff; box-shadow: 0 16px 40px rgba(15, 20, 22, .18); animation: pushp-in .25s ease-out; }
    .pushp-ic { display: grid; place-items: center; flex-shrink: 0; width: 38px; height: 38px; border-radius: 50%; background: var(--accent-soft); color: var(--accent); }
    .pushp-txt b { display: block; font-size: 14px; }
    .pushp-txt small { display: block; margin-top: 2px; font-size: 12px; color: var(--muted); line-height: 1.45; }
    .pushp-actions { display: flex; gap: 8px; margin-top: 10px; }
    .pushp-on { padding: 7px 14px; border: none; border-radius: 10px; background: var(--accent); color: #fff; font: inherit; font-size: 12.5px; font-weight: 600; cursor: pointer; }
    .pushp-later { padding: 7px 10px; border: none; background: none; color: var(--muted); font: inherit; font-size: 12.5px; cursor: pointer; }
    @keyframes pushp-in { from { transform: translateY(12px); opacity: 0; } to { transform: none; opacity: 1; } }
    @media (prefers-reduced-motion: reduce) { .pushp { animation: none; } }
    /* Phones: above the sticky booking bar, clear of the round contact buttons on the right. */
    @media (max-width: 640px) { .pushp { left: 12px; right: 74px; width: auto; bottom: calc(92px + env(safe-area-inset-bottom)); } }
  `,
})
export class PushPromptComponent implements OnInit, OnDestroy {
  private readonly push = inject(PushService);
  readonly visible = signal(false);
  readonly busy = signal(false);
  private timer?: ReturnType<typeof setTimeout>;

  ngOnInit(): void {
    // Already allowed earlier: keep this browser registered, no card.
    void this.push.refreshIfAllowed();
    this.timer = setTimeout(async () => {
      if (await this.push.shouldOffer()) this.visible.set(true);
    }, 6000);
  }

  ngOnDestroy(): void {
    if (this.timer) clearTimeout(this.timer);
  }

  async turnOn(): Promise<void> {
    this.busy.set(true);
    try {
      await this.push.enable();
    } catch {
      // Blocked or unsupported in this browser — nothing else to do.
    }
    this.busy.set(false);
    this.visible.set(false);
  }

  later(): void {
    this.push.dismiss();
    this.visible.set(false);
  }
}
