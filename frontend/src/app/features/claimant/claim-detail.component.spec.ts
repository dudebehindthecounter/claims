import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { NEVER, defer, of, throwError } from 'rxjs';
import { ClaimDetailComponent, MAX_POLLS } from './claim-detail.component';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimDetail, ClaimPriority } from '../../core/api/api-types';

function claim(priority: ClaimPriority): ClaimDetail {
  return {
    summary: { id: 'c1', reference: 'CLM-1', type: 'Motor', market: 'UK', status: 'Submitted', priority,
      claimedAmount: 1, reserve: null, assignedOfficerId: null, assignedOfficerName: null, submittedAt: '2026-01-01T00:00:00Z', ageDays: 0 },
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
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ id: 'c1' })) } },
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

describe('ClaimDetailComponent closed claim', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('a Rejected claim renders no response box and no upload input', () => {
    const rejected: ClaimDetail = {
      ...claim('High'),
      summary: { ...claim('High').summary, status: 'Rejected', reserve: null },
      decisionNotes: 'Not covered',
      informationRequests: [
        // cancelled by the server when the claim was rejected
        { id: 'r1', question: 'Photos?', requestedAt: '2026-01-02T00:00:00Z', response: null, respondedAt: null,
          cancelledAt: '2026-01-03T00:00:00Z' },
        // defensive: even an unanswered request must not offer a response box on a closed claim
        { id: 'r2', question: 'Report?', requestedAt: '2026-01-02T00:00:00Z', response: null, respondedAt: null,
          cancelledAt: null },
      ],
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: ClaimsApiService, useValue: { get: () => of(rejected) } },
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ id: 'c1' })) } },
      ],
    });
    const fixture = TestBed.createComponent(ClaimDetailComponent);
    vi.advanceTimersByTime(0);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Not covered');
    expect(el.textContent).not.toContain('Information requested');
    expect(el.querySelector('textarea')).toBeNull();
    expect(el.querySelector('input[type="file"]')).toBeNull();
    fixture.destroy();
  });

  it('an open claim with an open request shows the response box and the upload input', () => {
    const open: ClaimDetail = {
      ...claim('High'),
      summary: { ...claim('High').summary, status: 'InformationRequested' },
      informationRequests: [
        { id: 'r1', question: 'Photos?', requestedAt: '2026-01-02T00:00:00Z', response: null, respondedAt: null,
          cancelledAt: null },
      ],
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: ClaimsApiService, useValue: { get: () => of(open) } },
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ id: 'c1' })) } },
      ],
    });
    const fixture = TestBed.createComponent(ClaimDetailComponent);
    vi.advanceTimersByTime(0);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('textarea')).not.toBeNull();
    expect(el.querySelector('input[type="file"]')).not.toBeNull();
    fixture.destroy();
  });
});
