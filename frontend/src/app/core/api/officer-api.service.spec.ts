import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { OfficerApiService } from './officer-api.service';

describe('OfficerApiService', () => {
  let api: OfficerApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(OfficerApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pickup posts to /api/claims/{id}/pickup', () => {
    api.pickup('c1').subscribe();
    const call = http.expectOne('/api/claims/c1/pickup');
    expect(call.request.method).toBe('POST');
    call.flush({});
  });

  it('queue sends open=true when asked for open claims only', () => {
    api.queue({ assigned: 'me', open: true }).subscribe();
    const call = http.expectOne((r) => r.url === '/api/claims');
    expect(call.request.params.get('open')).toBe('true');
    call.flush({ items: [], page: 1, pageSize: 20, total: 0 });
  });

  it('queue maps filter to query params', () => {
    api.queue({ assigned: 'unassigned', market: 'UK' }).subscribe();
    const call = http.expectOne((r) => r.url === '/api/claims');
    expect(call.request.params.get('assigned')).toBe('unassigned');
    expect(call.request.params.get('market')).toBe('UK');
    expect(call.request.params.has('status')).toBe(false);
    call.flush({ items: [], page: 1, pageSize: 20, total: 0 });
  });

  it('decision calls send the documented bodies', () => {
    api.requestInfo('c1', 'q?').subscribe();
    expect(http.expectOne('/api/claims/c1/information-requests').request.body).toEqual({ question: 'q?' });
    api.adjustReserve('c1', 5).subscribe();
    const put = http.expectOne('/api/claims/c1/reserve');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ amount: 5 });
    api.settle('c1', 9, 'ok').subscribe();
    expect(http.expectOne('/api/claims/c1/settle').request.body).toEqual({ amount: 9, notes: 'ok' });
    api.reject('c1', 'no').subscribe();
    expect(http.expectOne('/api/claims/c1/reject').request.body).toEqual({ reason: 'no' });
  });
});
