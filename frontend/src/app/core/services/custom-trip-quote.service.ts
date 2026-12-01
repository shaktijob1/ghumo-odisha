import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse } from '../models/api-response.model';
import { CustomTripQuote, CustomTripQuoteRequest } from '../models/custom-dates.model';

/**
 * "Customize your trip" live price — choices in, total out (the API never sends the breakdown).
 * Its own service so it ships with the lazy trip page, not the initial bundle.
 */
@Injectable({ providedIn: 'root' })
export class CustomTripQuoteService {
  private readonly http = inject(HttpClient);

  getQuote(tripId: number, request: CustomTripQuoteRequest): Observable<CustomTripQuote> {
    return this.http.post<ApiResponse<CustomTripQuote>>(`${environment.apiUrl}/trips/${tripId}/custom-quote`, request).pipe(map((r) => r.data!));
  }
}
