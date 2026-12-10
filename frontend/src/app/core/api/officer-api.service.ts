import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ClaimDetail, PagedClaims } from './api-types';

export interface QueueFilter {
  status?: string;
  market?: string;
  type?: string;
  priority?: string;
  assigned?: 'me' | 'unassigned' | 'any';
  /** true: only open claims (not Settled or Rejected). */
  open?: boolean;
  page?: number;
}

@Injectable({ providedIn: 'root' })
export class OfficerApiService {
  private readonly http = inject(HttpClient);

  queue(filter: QueueFilter): Observable<PagedClaims> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filter)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<PagedClaims>('/api/claims', { params });
  }

  pickup(id: string): Observable<ClaimDetail> {
    return this.http.post<ClaimDetail>(`/api/claims/${id}/pickup`, {});
  }

  requestInfo(id: string, question: string): Observable<ClaimDetail> {
    return this.http.post<ClaimDetail>(`/api/claims/${id}/information-requests`, { question });
  }

  adjustReserve(id: string, amount: number): Observable<ClaimDetail> {
    return this.http.put<ClaimDetail>(`/api/claims/${id}/reserve`, { amount });
  }

  settle(id: string, amount: number, notes?: string): Observable<ClaimDetail> {
    return this.http.post<ClaimDetail>(`/api/claims/${id}/settle`, { amount, notes });
  }

  reject(id: string, reason: string): Observable<ClaimDetail> {
    return this.http.post<ClaimDetail>(`/api/claims/${id}/reject`, { reason });
  }
}
