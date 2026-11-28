import { Component, OnChanges, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TripAbout, TripAboutTag, TripInclusions } from '../../../core/models/trip.model';
import { AdminTripService } from '../../../core/services/admin-trip.service';
import { ToastService } from '../../../core/services/toast.service';
import { ABOUT_ICONS, ABOUT_ICON_KEYS, aboutIconPaths, inclusionTags } from '../../../shared/utils/trip-about';

/** Admin panel for the trip page's "About this trip" card: tagline, chips, perfect-for, safety note, closing line. */
@Component({
  selector: 'app-trip-about-editor',
  standalone: true,
  imports: [FormsModule],
  styles: `
    .ab-row { display: grid; grid-template-columns: 34px 170px minmax(0, 1fr) auto; gap: 8px; align-items: center; margin-bottom: 8px; }
    .ab-ic { width: 34px; height: 34px; border-radius: 999px; display: grid; place-items: center; background: var(--accent-soft); color: var(--accent); }
    .ab-x { border: 1px solid var(--line); background: #fff; border-radius: 10px; width: 34px; height: 34px; cursor: pointer; color: var(--danger); font-size: 16px; }
    .ab-tools { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 4px; }
    .ab-check { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; }
    @media (max-width: 640px) { .ab-row { grid-template-columns: 34px minmax(0, 1fr) auto; } .ab-row select { grid-column: 2 / 4; grid-row: 1; } .ab-row input { grid-column: 1 / 3; } }
  `,
  template: `
    <div class="formsec">
      <h4>About this trip</h4>
      <div class="sub">Shown on the trip page right under Duration / Next departure / Pickup. The trip description is the main text.</div>

      <label class="fld">
        <span class="lbl">Tagline (one line under the heading)</span>
        <input class="inp" maxlength="160" placeholder="A weekend escape to the Kashmir of Odisha, with people you haven't met yet." [(ngModel)]="tagline" />
      </label>

      <span class="lbl">Highlight chips</span>
      <p class="note" style="margin:2px 0 8px">Up to 8. Leave empty to show the trip's inclusions automatically.</p>
      @for (t of tags(); track $index; let i = $index) {
        <div class="ab-row">
          <span class="ab-ic" aria-hidden="true"><svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">@for (d of paths(t.icon); track $index) { <path [attr.d]="d"></path> }</svg></span>
          <select class="inp" [(ngModel)]="t.icon" aria-label="Icon">
            @for (k of iconKeys; track k) { <option [value]="k">{{ icons[k].label }}</option> }
          </select>
          <input class="inp" maxlength="40" placeholder="e.g. Strangers meetup" [(ngModel)]="t.label" aria-label="Chip text" />
          <button type="button" class="ab-x" aria-label="Remove chip" (click)="remove(tags, i)">×</button>
        </div>
      }
      <div class="ab-tools">
        <button type="button" class="addbtn" [disabled]="tags().length >= 8" (click)="add(tags, 'star')">+ Add chip</button>
        <button type="button" class="addbtn" [disabled]="tags().length >= 8" (click)="addFromInclusions()">+ Add from inclusions</button>
      </div>

      <span class="lbl" style="display:block;margin-top:16px">Perfect for</span>
      <p class="note" style="margin:2px 0 8px">Up to 6, e.g. Solo travellers, Friend groups, First-time trippers. Hidden when empty.</p>
      @for (t of perfectFor(); track $index; let i = $index) {
        <div class="ab-row">
          <span class="ab-ic" aria-hidden="true"><svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">@for (d of paths(t.icon); track $index) { <path [attr.d]="d"></path> }</svg></span>
          <select class="inp" [(ngModel)]="t.icon" aria-label="Icon">
            @for (k of iconKeys; track k) { <option [value]="k">{{ icons[k].label }}</option> }
          </select>
          <input class="inp" maxlength="40" placeholder="e.g. Solo travellers" [(ngModel)]="t.label" aria-label="Perfect for text" />
          <button type="button" class="ab-x" aria-label="Remove item" (click)="remove(perfectFor, i)">×</button>
        </div>
      }
      <div class="ab-tools">
        <button type="button" class="addbtn" [disabled]="perfectFor().length >= 6" (click)="add(perfectFor, 'user')">+ Add item</button>
      </div>

      <div class="f2" style="margin-top:16px">
        <label class="fld">
          <span class="lbl">Safety note heading</span>
          <input class="inp" maxlength="60" placeholder="A safe, respectful group" [(ngModel)]="safetyTitle" />
        </label>
        <label class="fld">
          <span class="lbl">Closing line</span>
          <input class="inp" maxlength="80" placeholder="Come as strangers, leave as friends" [(ngModel)]="closingLine" />
        </label>
      </div>
      <label class="fld">
        <span class="lbl">Safety note (hidden when empty)</span>
        <textarea class="inp" rows="2" maxlength="400" placeholder="Misconduct or harassment isn't tolerated. Anyone breaking group rules may be asked to leave, without a refund." [(ngModel)]="safetyText"></textarea>
      </label>
      <label class="ab-check"><input type="checkbox" [(ngModel)]="showCoordinators" /> Show "Lady coordinator · Gents coordinator" tags</label>

      <div style="margin-top:14px">
        <button type="button" class="btn sm" [disabled]="saving()" (click)="save()">{{ saving() ? 'Saving…' : 'Save about section' }}</button>
      </div>
    </div>
  `,
})
export class TripAboutEditorComponent implements OnChanges {
  private readonly tripService = inject(AdminTripService);
  private readonly toast = inject(ToastService);

  readonly tripId = input.required<number>();
  readonly about = input<TripAbout | null | undefined>(null);
  readonly inclusions = input.required<TripInclusions>();

  readonly icons = ABOUT_ICONS;
  readonly iconKeys = ABOUT_ICON_KEYS;
  readonly paths = aboutIconPaths;

  readonly tags = signal<TripAboutTag[]>([]);
  readonly perfectFor = signal<TripAboutTag[]>([]);
  readonly saving = signal(false);
  tagline = '';
  safetyTitle = '';
  safetyText = '';
  closingLine = '';
  showCoordinators = true;

  // The form reloads the trip after every photo / date edit; only reset when the saved card really changed,
  // so unsaved typing here survives those reloads.
  private applied: string | null = null;

  ngOnChanges(): void {
    const a = this.about();
    const json = JSON.stringify(a ?? null);
    if (json === this.applied) return;
    this.applied = json;
    this.tagline = a?.tagline ?? '';
    this.tags.set((a?.tags ?? []).map((t) => ({ ...t })));
    this.perfectFor.set((a?.perfectFor ?? []).map((t) => ({ ...t })));
    this.safetyTitle = a?.safetyTitle ?? '';
    this.safetyText = a?.safetyText ?? '';
    this.closingLine = a?.closingLine ?? '';
    this.showCoordinators = a?.showCoordinators ?? true;
  }

  add(list: typeof this.tags, icon: string): void {
    list.update((l) => [...l, { icon, label: '' }]);
  }

  remove(list: typeof this.tags, index: number): void {
    list.update((l) => l.filter((_, i) => i !== index));
  }

  /** Appends a chip for each ticked inclusion not already on the list. */
  addFromInclusions(): void {
    const have = new Set(this.tags().map((t) => t.label.trim().toLowerCase()));
    const fresh = inclusionTags(this.inclusions()).filter((t) => !have.has(t.label.toLowerCase()));
    if (fresh.length === 0) {
      this.toast.info('No new inclusions to add — tick them under Basic information first.');
      return;
    }
    this.tags.update((l) => [...l, ...fresh].slice(0, 8));
  }

  save(): void {
    this.saving.set(true);
    const clean = (l: TripAboutTag[]) => l.filter((t) => t.label.trim()).map((t) => ({ icon: t.icon, label: t.label.trim() }));
    this.tripService
      .updateAbout(this.tripId(), {
        tagline: this.tagline.trim() || null,
        tags: clean(this.tags()),
        perfectFor: clean(this.perfectFor()),
        safetyTitle: this.safetyTitle.trim() || null,
        safetyText: this.safetyText.trim() || null,
        closingLine: this.closingLine.trim() || null,
        showCoordinators: this.showCoordinators,
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.toast.success('About section saved.');
        },
        error: () => this.saving.set(false),
      });
  }
}
