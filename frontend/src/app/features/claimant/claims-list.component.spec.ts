import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { ClaimsListComponent } from './claims-list.component';

describe('ClaimsListComponent', () => {
  it('renders money in GBP', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const fixture = TestBed.createComponent(ClaimsListComponent);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController).expectOne('/api/claims/mine').flush([
      {
        id: 'c1', reference: 'CLM-1', type: 'Motor', market: 'UK', status: 'Submitted', priority: 'Normal',
        claimedAmount: 1000, reserve: null, assignedOfficerId: null, assignedOfficerName: null,
        submittedAt: '2026-01-01T00:00:00Z', ageDays: 1,
      },
    ]);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('£1,000.00');
  });
});
