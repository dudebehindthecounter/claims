import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { NEVER, defer, of, throwError } from 'rxjs';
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

  function setup(priorities: (ClaimPriority | 'error' | 'hang')[]) {
    let n = 0;
    // defer: like HttpClient, every subscription (including retries) makes a new request
    const get = vi.fn();
    const api = () => defer(() => {
      get();
      const p = priorities[Math.min(n++, priorities.length - 1)];
      if (p === 'hang') return NEVER;
      return p === 'error' ? throwError(() => new Error('boom')) : of(claim(p));
    });
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: ClaimsApiService, useValue: { get: api } },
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

  it('survives a transient poll error and shows the triaged priority', () => {
    const { fixture, get } = setup(['error', 'High']);
    vi.advanceTimersByTime(0);
    fixture.detectChanges();
    vi.advanceTimersByTime(3001);
    fixture.detectChanges();
    expect(get).toHaveBeenCalledTimes(2);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Priority: High');
    expect(text).not.toContain('Assessing your claim');
    fixture.destroy();
  });

  it('ends the assessing state with a message when every poll fails', () => {
    const { fixture } = setup(['Unassessed', 'error']);
    fixture.detectChanges();
    vi.advanceTimersByTime(3000 * 10);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).not.toContain('Assessing your claim');
    expect(text).toContain('Reload the page');
    fixture.destroy();
  });

  it('times out a stalled poll request and retries it', () => {
    const { fixture, get } = setup(['hang', 'High']);
    fixture.detectChanges();
    vi.advanceTimersByTime(0);
    vi.advanceTimersByTime(10_000 + 3001);
    fixture.detectChanges();
    expect(get).toHaveBeenCalledTimes(2);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Priority: High');
    fixture.destroy();
  });

  it('ends the assessing state when every poll request hangs', () => {
    const { fixture } = setup(['hang']);
    fixture.detectChanges();
    vi.advanceTimersByTime(60_000);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).not.toContain('Assessing your claim');
    fixture.destroy();
  });
});
