import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ClaimDetail, ClaimSummary, DocumentDto, SubmitClaimRequest } from './api-types';

@Injectable({ providedIn: 'root' })
export class ClaimsApiService {
  private readonly http = inject(HttpClient);

  mine(): Observable<ClaimSummary[]> {
    return this.http.get<ClaimSummary[]>('/api/claims/mine');
  }

  get(id: string): Observable<ClaimDetail> {
    return this.http.get<ClaimDetail>(`/api/claims/${id}`);
  }

  submit(req: SubmitClaimRequest): Observable<ClaimDetail> {
    return this.http.post<ClaimDetail>('/api/claims', req);
  }

  respond(id: string, requestId: string, response: string): Observable<ClaimDetail> {
    return this.http.post<ClaimDetail>(`/api/claims/${id}/information-requests/${requestId}/response`, {
      response,
    });
  }

  upload(id: string, file: File): Observable<DocumentDto> {
    const body = new FormData();
    body.append('file', file, file.name);
    return this.http.post<DocumentDto>(`/api/claims/${id}/documents`, body);
  }

  downloadUrl(id: string, docId: string): string {
    return `/api/claims/${id}/documents/${docId}`;
  }

  /** Fetches the file with the bearer header (interceptor); a plain link would be unauthenticated. */
  download(id: string, docId: string): Observable<Blob> {
    return this.http.get(this.downloadUrl(id, docId), { responseType: 'blob' });
  }
}
