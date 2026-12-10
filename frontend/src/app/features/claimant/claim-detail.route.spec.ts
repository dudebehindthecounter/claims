import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { ClaimDetailComponent } from './claim-detail.component';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimDetail } from '../../core/api/api-types';

function claim(id: string, incidentDate = '2026-12-05'): ClaimDetail {
  return {
    summary: { id, reference: `CLM-${id}`, type: 'Motor', market: 'UK', status: 'UnderReview', priority: 'Normal',
      claimedAmount: 1, reserve: null, assignedOfficerId: null, assignedOfficerName: null, submittedAt: '2026-12-06T10:00:00Z', ageDays: 1 },
    policyNumber: 'P', incidentDate, description: 'd', motor: null, property: null,
    settledAmount: null, decisionNotes: null, informationRequests: [], documents: [], timeline: [],
  };
}

function render(params: BehaviorSubject<ParamMap>) {
  const get = vi.fn((id: string) => of(claim(id)));
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      { provide: ClaimsApiService, useValue: { get } },
      { provide: ActivatedRoute, useValue: { paramMap: params } },
    ],
  });
  const fixture = TestBed.createComponent(ClaimDetailComponent);
  vi.advanceTimersByTime(0); // the first poll fires on timer(0)
  fixture.detectChanges();
  return { fixture, get, text: () => (fixture.nativeElement as HTMLElement).textContent ?? '' };
}

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

const env = (globalThis as unknown as { process: { env: Record<string, string | undefined> } }).process.env;

describe('ClaimDetailComponent incident date', () => {
  const original = env['TZ'];
  afterEach(() => (env['TZ'] = original));

  // The API sends a date-only string. Formatting it with a 'UTC' timezone shifted it back a day east of UTC
  // ("2026-12-05" showed as "4 Dec 2026" in Asia/Kuala_Lumpur), because Angular parses date-only strings as local midnight.
  for (const tz of ['Asia/Kuala_Lumpur', 'America/New_York', 'UTC']) {
    it(`shows the calendar day as sent, in ${tz}`, () => {
      env['TZ'] = tz;
      const { fixture, text } = render(new BehaviorSubject(convertToParamMap({ id: 'c1' })));
      expect(text()).toContain('5 Dec 2026');
      expect(text()).not.toContain('4 Dec 2026');
      fixture.destroy();
    });
  }
});

describe('ClaimDetailComponent route reuse', () => {
  it('loads the new claim when only the :id param changes', () => {
    const params = new BehaviorSubject(convertToParamMap({ id: 'c1' }));
    const { fixture, get, text } = render(params);
    expect(text()).toContain('CLM-c1');

    params.next(convertToParamMap({ id: 'c2' }));
    vi.advanceTimersByTime(0);
    fixture.detectChanges();
    expect(get).toHaveBeenLastCalledWith('c2');
    expect(text()).toContain('CLM-c2');
    expect(text()).not.toContain('CLM-c1');
    fixture.destroy();
  });
});
