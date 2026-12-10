import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { of } from 'rxjs';
import { ClaimDetailComponent, MAX_POLLS } from './claim-detail.component';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimDetail, ClaimPriority } from '../../core/api/api-types';

function claim(priority: ClaimPriority): ClaimDetail {
  return {
    summary: { id: 'c1', reference: 'CLM-1', type: 'Motor', market: 'UK', status: 'Submitted', priority,
      claimedAmount: 1, reserve: 0, assignedOfficerId: null, assignedOfficerName: null, submittedAt: '2026-01-01T00:00:00Z', ageDays: 0 },
    policyNumber: 'P', incidentDate: '2026-01-01', description: 'd', motor: null, property: null,
    settledAmount: null, decisionNotes: null, informationRequests: [], documents: [], timeline: [],
  };
}

describe('ClaimDetailComponent polling', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function setup(priorities: ClaimPriority[]) {
    let n = 0;
    const get = vi.fn(() => of(claim(priorities[Math.min(n++, priorities.length - 1)])));
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: ClaimsApiService, useValue: { get } },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => 'c1' } } } },
      ],
    });
    const fixture = TestBed.createComponent(ClaimDetailComponent);
    return { fixture, get };
  }

  it('polls every 3s while Unassessed and stops once assessed', () => {
    const { fixture, get } = setup(['Unassessed', 'Unassessed', 'High']);
    vi.advanceTimersByTime(0);
    expect(get).toHaveBeenCalledTimes(1);
    vi.advanceTimersByTime(3000);
    vi.advanceTimersByTime(3000);
    expect(get).toHaveBeenCalledTimes(3);
    vi.advanceTimersByTime(30000);
    expect(get).toHaveBeenCalledTimes(3);
    fixture.destroy();
  });

  it('gives up after the maximum number of polls', () => {
    const { fixture, get } = setup(['Unassessed']);
    vi.advanceTimersByTime(3000 * (MAX_POLLS + 5));
    expect(get).toHaveBeenCalledTimes(MAX_POLLS);
    fixture.destroy();
  });
});
