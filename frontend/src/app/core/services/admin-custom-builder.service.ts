import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse } from '../models/api-response.model';
import { AdminCustomBuilder, CustomBuilderSettings, CustomTripRates } from '../models/custom-dates.model';

/**
 * Admin → Trip → "Customize your trip" rates. Its own service so it ships with the lazy admin trip
 * form, not the initial bundle.
 */
@Injectable({ providedIn: 'root' })
export class AdminCustomBuilderService {
  private readonly http = inject(HttpClient);

  /** The trip's rates — the suggested defaults when not set up yet (see isSaved). */
  get(tripId: number): Observable<AdminCustomBuilder> {
    return this.http.get<ApiResponse<AdminCustomBuilder>>(`${environment.apiUrl}/admin/trips/${tripId}/custom-builder`).pipe(map((r) => r.data!));
  }

  save(tripId: number, request: CustomBuilderSettings): Observable<AdminCustomBuilder> {
    return this.http.put<ApiResponse<AdminCustomBuilder>>(`${environment.apiUrl}/admin/trips/${tripId}/custom-builder`, request).pipe(map((r) => r.data!));
  }

  /** Stay, food and agency rates — saved once, used by every trip. */
  saveRates(request: CustomTripRates): Observable<CustomTripRates> {
    return this.http.put<ApiResponse<CustomTripRates>>(`${environment.apiUrl}/admin/custom-trip-rates`, request).pipe(map((r) => r.data!));
  }
}
