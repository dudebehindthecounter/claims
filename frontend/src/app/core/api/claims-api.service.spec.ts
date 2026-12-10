import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ClaimsApiService } from './claims-api.service';
import { SubmitClaimRequest } from './api-types';

describe('ClaimsApiService', () => {
  let api: ClaimsApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ClaimsApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('submit posts to /api/claims', () => {
    const req: SubmitClaimRequest = {
      type: 'Motor',
      market: 'UK',
      policyNumber: 'P-1',
      incidentDate: '2026-01-02',
      description: 'Bump',
      claimedAmount: 100.5,
      motor: { vehicleRegistration: 'AB12 CDE', thirdPartyInvolved: false },
      property: null,
    };
    api.submit(req).subscribe();
    const call = http.expectOne('/api/claims');
    expect(call.request.method).toBe('POST');
    expect(call.request.body.type).toBe('Motor');
    call.flush({});
  });

  it('respond posts the response text to the information request', () => {
    api.respond('c1', 'r1', 'here you go').subscribe();
    const call = http.expectOne('/api/claims/c1/information-requests/r1/response');
    expect(call.request.method).toBe('POST');
    expect(call.request.body).toEqual({ response: 'here you go' });
    call.flush({});
  });

  it('upload sends multipart field "file"', () => {
    const file = new File(['x'], 'a.pdf', { type: 'application/pdf' });
    api.upload('c1', file).subscribe();
    const call = http.expectOne('/api/claims/c1/documents');
    expect(call.request.method).toBe('POST');
    expect((call.request.body as FormData).get('file')).toBeInstanceOf(File);
    call.flush({});
  });

  it('downloadUrl builds the document url', () => {
    expect(api.downloadUrl('c1', 'd1')).toBe('/api/claims/c1/documents/d1');
  });
});
