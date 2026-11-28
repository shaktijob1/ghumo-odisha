import { Component, computed, input } from '@angular/core';
import { TripDetail } from '../../core/models/trip.model';
import { aboutIconPaths, inclusionTags } from '../../shared/utils/trip-about';

/**
 * "About this trip" on the trip page, right under the key facts: the admin's tagline, highlight chips
 * (the inclusions when none are set), the description, perfect-for tiles, safety note and closing line.
 */
@Component({
  selector: 'app-trip-about-card',
  standalone: true,
  styles: `
    .tdabout-sec { position: relative; overflow: hidden; border-color: #D3EBE2; background: linear-gradient(135deg, #EEF7F3 0%, #FFFFFF 45%, #FFF7EA 100%); }
    .tdabout-sec::before { content: ""; position: absolute; left: 0; right: 0; top: 0; height: 4px; background: linear-gradient(90deg, var(--accent), #2F8F7A 40%, #E08A1E); }
    .tdsafe { list-style: none; display: flex; flex-wrap: wrap; gap: 8px; margin: 16px 0 0; padding: 0; }
    .tdsafe-tag { display: inline-flex; align-items: center; gap: 6px; padding: 6px 12px; border-radius: 999px; font-size: 12.5px; font-weight: 600; border: 1px solid #D3EBE2; background: #E6F2EE; color: var(--accent); }
    .tdsafe-tag[data-tone="1"] { border-color: #D8E4F1; background: #EFF4FA; color: #2F5B86; }
    .tdsafe-tag[data-tone="2"] { border-color: #E4DAF0; background: #F5F0FA; color: #5E3F8C; }
    .tdabout-sec .tdsec-head p { font-size: 13.5px; color: #4A5458; margin-top: 4px; }
    .tdab-tags { list-style: none; display: flex; flex-wrap: wrap; gap: 8px; margin: 0 0 16px; padding: 0; }
    .tdab-tag { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 999px; font-size: 13.5px; font-weight: 500; background: #DDF1E9; color: #0B4F41; }
    .tdab-tag[data-tone="1"] { background: #FBE6DC; color: #8A3412; }
    .tdab-tag svg { flex: none; }
    .tdab-for-l { margin: 18px 0 8px; font-size: 13px; color: var(--muted); }
    .tdab-for { list-style: none; display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 10px; margin: 0; padding: 0; }
    .tdab-for li { display: flex; align-items: center; gap: 8px; padding: 11px 14px; border-radius: 10px; background: rgba(247, 248, 248, .85); font-size: 13.5px; font-weight: 500; color: var(--ink); }
    .tdab-for li svg { flex: none; color: #33403F; }
    .tdab-safe { margin: 18px 0 0; padding: 12px 16px; border-left: 3px solid #D2552B; border-radius: 4px; background: #FBEAE3; }
    .tdab-safe b { display: flex; align-items: center; gap: 6px; font-size: 14px; font-weight: 600; color: #7A2E14; }
    .tdab-safe p { margin: 4px 0 0; font-size: 13px; line-height: 1.6; color: #9A3B1C; }
    .tdab-close { margin: 20px 0 0; text-align: center; font-family: Georgia, 'Times New Roman', serif; font-size: 22px; line-height: 1.3; color: var(--accent); }
    .tdab-coord { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 10px; margin-top: 18px; padding-top: 14px; border-top: 1px solid var(--line); }
    .tdab-coord .tdsafe { margin: 0; }
    .tdab-coord > span { font-size: 12.5px; color: var(--muted); }
    @media (max-width: 640px) { .tdab-close { font-size: 19px; } .tdab-for { grid-template-columns: 1fr 1fr; } }
  `,
  template: `
    <!-- About this trip: the admin's tagline, highlight chips (or the inclusions), perfect-for, safety note. -->
    @let ab = card();
    @let t = trip();
    <section class="tdsec tdabout-sec">
      <div class="tdsec-head"><div><h2>About <span class="up-g">this </span><span class="up-o">trip</span></h2>@if (ab.tagline) { <p>{{ ab.tagline }}</p> }</div></div>
      @if (ab.tags.length > 0) {
        <ul class="tdab-tags" aria-label="Trip highlights">
          @for (tag of ab.tags; track $index) {
            <li class="tdab-tag" [attr.data-tone]="$index % 2"><svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">@for (d of aboutIcon(tag.icon); track $index) { <path [attr.d]="d"></path> }</svg>{{ tag.label }}</li>
          }
        </ul>
      }
      <p class="tdabout">{{ t.description }}</p>
      @if (ab.perfectFor.length > 0) {
        <div class="tdab-for-l">Perfect for</div>
        <ul class="tdab-for">
          @for (pf of ab.perfectFor; track $index) {
            <li><svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">@for (d of aboutIcon(pf.icon); track $index) { <path [attr.d]="d"></path> }</svg>{{ pf.label }}</li>
          }
        </ul>
      }
      @if (ab.safetyText) {
        <div class="tdab-safe" role="note">
          <b><svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path></svg>{{ ab.safetyTitle || 'A safe, respectful group' }}</b>
          <p>{{ ab.safetyText }}</p>
        </div>
      }
      @if (ab.closingLine) {
        <p class="tdab-close">{{ ab.closingLine }}</p>
      }
      @if (ab.showCoordinators) {
        <!-- Safety tags: bigger groups travel with both a lady and a gents coordinator. -->
        <div class="tdab-coord">
          <ul class="tdsafe" aria-label="Safety on this trip">
            <li class="tdsafe-tag" data-tone="0"><svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path></svg>Lady coordinator</li>
            <li class="tdsafe-tag" data-tone="1"><svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path></svg>Gents coordinator</li>
          </ul>
          <span>on every bigger group</span>
        </div>
      }
    </section>
  `,
})
export class TripAboutCardComponent {
  readonly trip = input.required<TripDetail>();

  readonly card = computed(() => {
    const t = this.trip();
    const a = t.about;
    return {
      tagline: a?.tagline ?? null,
      tags: a?.tags?.length ? a.tags : inclusionTags(t.inclusions).slice(0, 6),
      perfectFor: a?.perfectFor ?? [],
      safetyTitle: a?.safetyTitle ?? null,
      safetyText: a?.safetyText ?? null,
      closingLine: a?.closingLine ?? null,
      showCoordinators: a?.showCoordinators ?? true,
    };
  });

  readonly aboutIcon = aboutIconPaths;
}
