import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { LiabilitySummary, MyWorkload, TeamWorkload } from './api-types';

@Injectable({ providedIn: 'root' })
export class ReportingApiService {
  private readonly http = inject(HttpClient);

  myWorkload(): Observable<MyWorkload> {
    return this.http.get<MyWorkload>('/api/workload/me');
  }

  teamWorkload(): Observable<TeamWorkload> {
    return this.http.get<TeamWorkload>('/api/workload/team');
  }

  liability(): Observable<LiabilitySummary> {
    return this.http.get<LiabilitySummary>('/api/liability/summary');
  }
}
