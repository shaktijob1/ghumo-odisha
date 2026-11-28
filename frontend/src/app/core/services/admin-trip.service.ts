import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, from, map, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { compressImage } from '../../shared/utils/compress-image';
import { ApiResponse, PagedResult } from '../models/api-response.model';
import { TripBookingState, TripStatus } from '../models/enums.model';
import {
  AddDateSlotRequest,
  AddItineraryDayRequest,
  AddItineraryPointRequest,
  AddPickupPointRequest,
  AdminTripDetail,
  AdminTripListItem,
  CreateTripRequest,
  TripAbout,
  UpdateDateSlotRequest,
  UpdateItineraryDayRequest,
  UpdateItineraryPointRequest,
  UpdatePickupPointRequest,
  UpdateTripRequest,
} from '../models/trip.model';
import { AdminCustomPricing, SaveCustomPricingRequest } from '../models/custom-dates.model';

const base = () => `${environment.apiUrl}/admin`;

@Injectable({ providedIn: 'root' })
export class AdminTripService {
  constructor(private readonly http: HttpClient) {}

  getTrips(page: number, pageSize: number, search?: string, status?: TripStatus | null): Observable<PagedResult<AdminTripListItem>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search) params = params.set('search', search);
    if (status !== null && status !== undefined) params = params.set('status', status);

    return this.http
      .get<ApiResponse<PagedResult<AdminTripListItem>>>(`${base()}/trips`, { params })
      .pipe(map((r) => r.data!));
  }

  getTrip(id: number): Observable<AdminTripDetail> {
    return this.http.get<ApiResponse<AdminTripDetail>>(`${base()}/trips/${id}`).pipe(map((r) => r.data!));
  }

  /** "Choose your own dates" pricing: lengths offered and group-size package prices, with warnings. */
  getCustomPricing(tripId: number): Observable<AdminCustomPricing> {
    return this.http.get<ApiResponse<AdminCustomPricing>>(`${base()}/trips/${tripId}/custom-pricing`).pipe(map((r) => r.data!));
  }

  /** Replaces the trip's whole custom-dates pricing (an empty list switches the option off). */
  saveCustomPricing(tripId: number, request: SaveCustomPricingRequest): Observable<AdminCustomPricing> {
    return this.http.put<ApiResponse<AdminCustomPricing>>(`${base()}/trips/${tripId}/custom-pricing`, request).pipe(map((r) => r.data!));
  }

  createTrip(request: CreateTripRequest): Observable<{ tripId: number }> {
    return this.http.post<ApiResponse<{ tripId: number }>>(`${base()}/trips`, request).pipe(map((r) => r.data!));
  }

  updateTrip(id: number, request: UpdateTripRequest): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/trips/${id}`, request).pipe(map(() => undefined));
  }

  /** Mark the whole trip Open, Booked (fully booked) or Closed for online bookings. */
  setBookingState(id: number, bookingState: TripBookingState): Observable<string> {
    return this.http.put<ApiResponse<object>>(`${base()}/trips/${id}/booking-state`, { bookingState }).pipe(map((r) => r.message));
  }

  deleteTrip(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/trips/${id}`).pipe(map(() => undefined));
  }

  /** Save the trip page's "About this trip" card. */
  updateAbout(id: number, about: TripAbout): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/trips/${id}/about`, about).pipe(map(() => undefined));
  }

  activateTrip(id: number): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/trips/${id}/activate`, {}).pipe(map(() => undefined));
  }

  // Photos
  addTripPhoto(tripId: number, file: File): Observable<void> {
    return this.uploadPhoto(`${base()}/trips/${tripId}/photos`, file);
  }

  deleteTripPhoto(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/trip-photos/${id}`).pipe(map(() => undefined));
  }

  updateTripPhotoOrder(id: number, displayOrder: number): Observable<void> {
    return this.http
      .put<ApiResponse<object>>(`${base()}/trip-photos/${id}/order`, { displayOrder })
      .pipe(map(() => undefined));
  }

  // Highlights
  addHighlight(tripId: number, placeName: string, description: string, photo: File): Observable<void> {
    return from(compressImage(photo)).pipe(
      switchMap((ready) => {
        const form = new FormData();
        form.append('placeName', placeName);
        form.append('description', description);
        form.append('photo', ready);
        return this.http.post<ApiResponse<object>>(`${base()}/trips/${tripId}/highlights`, form);
      }),
      map(() => undefined),
    );
  }

  updateHighlight(id: number, placeName: string, description: string, displayOrder: number, photo?: File | null): Observable<void> {
    return from(photo ? compressImage(photo) : Promise.resolve(null)).pipe(
      switchMap((ready) => {
        const form = new FormData();
        form.append('placeName', placeName);
        form.append('description', description);
        form.append('displayOrder', String(displayOrder));
        if (ready) form.append('photo', ready);
        return this.http.put<ApiResponse<object>>(`${base()}/highlights/${id}`, form);
      }),
      map(() => undefined),
    );
  }

  deleteHighlight(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/highlights/${id}`).pipe(map(() => undefined));
  }

  // Date slots
  addDateSlot(tripId: number, request: AddDateSlotRequest): Observable<void> {
    return this.http.post<ApiResponse<object>>(`${base()}/trips/${tripId}/date-slots`, request).pipe(map(() => undefined));
  }

  updateDateSlot(id: number, request: UpdateDateSlotRequest): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/date-slots/${id}`, request).pipe(map(() => undefined));
  }

  /** One price for every date of the trip starting in `month` ("2026-11"); null = back to the trip's price. Returns the API message. */
  setMonthPrice(tripId: number, month: string, pricePerPerson: number | null): Observable<string> {
    return this.http
      .put<ApiResponse<object>>(`${base()}/trips/${tripId}/date-slots/month-price`, { month, pricePerPerson })
      .pipe(map((r) => r.message));
  }

  deleteDateSlot(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/date-slots/${id}`).pipe(map(() => undefined));
  }

  // Itinerary
  addItineraryDay(tripId: number, request: AddItineraryDayRequest): Observable<void> {
    return this.http.post<ApiResponse<object>>(`${base()}/trips/${tripId}/itinerary-days`, request).pipe(map(() => undefined));
  }

  updateItineraryDay(id: number, request: UpdateItineraryDayRequest): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/itinerary-days/${id}`, request).pipe(map(() => undefined));
  }

  deleteItineraryDay(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/itinerary-days/${id}`).pipe(map(() => undefined));
  }

  addItineraryPoint(dayId: number, request: AddItineraryPointRequest): Observable<void> {
    return this.http.post<ApiResponse<object>>(`${base()}/itinerary-days/${dayId}/points`, request).pipe(map(() => undefined));
  }

  updateItineraryPoint(id: number, request: UpdateItineraryPointRequest): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/itinerary-points/${id}`, request).pipe(map(() => undefined));
  }

  deleteItineraryPoint(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/itinerary-points/${id}`).pipe(map(() => undefined));
  }

  // Room photos
  addRoomPhoto(tripId: number, file: File): Observable<void> {
    return this.uploadPhoto(`${base()}/trips/${tripId}/room-photos`, file);
  }

  deleteRoomPhoto(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/room-photos/${id}`).pipe(map(() => undefined));
  }

  updateRoomPhotoOrder(id: number, displayOrder: number): Observable<void> {
    return this.http
      .put<ApiResponse<object>>(`${base()}/room-photos/${id}/order`, { displayOrder })
      .pipe(map(() => undefined));
  }

  // Vehicle photos
  addVehiclePhoto(tripId: number, file: File): Observable<void> {
    return this.uploadPhoto(`${base()}/trips/${tripId}/vehicle-photos`, file);
  }

  deleteVehiclePhoto(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/vehicle-photos/${id}`).pipe(map(() => undefined));
  }

  updateVehiclePhotoOrder(id: number, displayOrder: number): Observable<void> {
    return this.http
      .put<ApiResponse<object>>(`${base()}/vehicle-photos/${id}/order`, { displayOrder })
      .pipe(map(() => undefined));
  }

  // Itinerary PDF
  uploadItineraryPdf(tripId: number, file: File): Observable<void> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ApiResponse<object>>(`${base()}/trips/${tripId}/itinerary-pdf`, form).pipe(map(() => undefined));
  }

  deleteItineraryPdf(tripId: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/trips/${tripId}/itinerary-pdf`).pipe(map(() => undefined));
  }

  /** Photos are shrunk in the browser first (max 1600px, JPEG), so the site never serves multi-MB originals. */
  private uploadPhoto(url: string, file: File): Observable<void> {
    return from(compressImage(file)).pipe(
      switchMap((ready) => {
        const form = new FormData();
        form.append('file', ready);
        return this.http.post<ApiResponse<object>>(url, form);
      }),
      map(() => undefined),
    );
  }

  // Pickup points
  addPickupPoint(tripId: number, request: AddPickupPointRequest): Observable<void> {
    return this.http.post<ApiResponse<object>>(`${base()}/trips/${tripId}/pickup-points`, request).pipe(map(() => undefined));
  }

  updatePickupPoint(id: number, request: UpdatePickupPointRequest): Observable<void> {
    return this.http.put<ApiResponse<object>>(`${base()}/pickup-points/${id}`, request).pipe(map(() => undefined));
  }

  deletePickupPoint(id: number): Observable<void> {
    return this.http.delete<ApiResponse<object>>(`${base()}/pickup-points/${id}`).pipe(map(() => undefined));
  }
}
