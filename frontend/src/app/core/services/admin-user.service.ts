import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse } from '../models/api-response.model';

/** "Admin" (everything) or "CrmAgent" (only the CRM, only their assigned customers). */
export type AdminRole = 'Admin' | 'CrmAgent';

export interface AdminUser {
  adminUserId: number;
  username: string;
  email: string;
  role: AdminRole;
  isDisabled: boolean;
  createdAt: string;
  lastLoginAt: string | null;
  /** CRM customers assigned to this person. */
  assignedCustomers: number;
}

/** Admin → Team. */
@Injectable({ providedIn: 'root' })
export class AdminUserService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/admin/users`;

  getUsers(): Observable<AdminUser[]> {
    return this.http.get<ApiResponse<AdminUser[]>>(this.base).pipe(map((r) => r.data ?? []));
  }

  create(request: { username: string; email: string; password: string; role: AdminRole }): Observable<void> {
    return this.http.post<ApiResponse<unknown>>(this.base, request).pipe(map(() => undefined));
  }

  update(id: number, request: { email: string; role: AdminRole; isDisabled: boolean }): Observable<void> {
    return this.http.put<ApiResponse<unknown>>(`${this.base}/${id}`, request).pipe(map(() => undefined));
  }

  resetPassword(id: number, password: string): Observable<void> {
    return this.http.put<ApiResponse<unknown>>(`${this.base}/${id}/password`, { password }).pipe(map(() => undefined));
  }
}
