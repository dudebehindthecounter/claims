import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { MatDialog } from '@angular/material/dialog';
import { BehaviorSubject, of } from 'rxjs';
import { OfficerClaimDetailComponent } from './officer-claim-detail.component';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { OfficerApiService } from '../../core/api/officer-api.service';
import { AuthService } from '../../core/auth/auth.service';
import { ClaimDetail } from '../../core/api/api-types';

const claim: ClaimDetail = {
  summary: { id: 'c1', reference: 'CLM-1', type: 'Motor', market: 'UK', status: 'UnderReview', priority: 'High',
    claimedAmount: 1000, reserve: 500, assignedOfficerId: 'me', assignedOfficerName: 'Olivia Officer',
    submittedAt: '2026-01-01T00:00:00Z', ageDays: 3 },
  policyNumber: 'P', incidentDate: '2026-01-01', description: 'd', motor: null, property: null,
  settledAmount: null, decisionNotes: null, informationRequests: [], documents: [], timeline: [],
};

describe('OfficerClaimDetailComponent actions', () => {
  function setup(confirmed: boolean) {
    const reject = vi.fn(() => of({ ...claim, summary: { ...claim.summary, status: 'Rejected' as const } }));
    const open = vi.fn(() => ({ afterClosed: () => of(confirmed) }));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ClaimsApiService, useValue: { get: () => of(claim) } },
        { provide: OfficerApiService, useValue: { reject } },
        { provide: AuthService, useValue: { user: signal({ id: 'me', email: 'o@x', displayName: 'Olivia Officer', role: 'ClaimsOfficer' }) } },
        { provide: MatDialog, useValue: { open } },
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ id: 'c1' })) } },
      ],
    });
    const fixture = TestBed.createComponent(OfficerClaimDetailComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const textarea = el.querySelector<HTMLTextAreaElement>('[data-testid="reject"]')!.closest('form')!.querySelector('textarea')!;
    textarea.value = 'Not covered';
    textarea.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    // a real submit event: this only reaches submitReject() when the form has a form directive
    el.querySelector<HTMLButtonElement>('[data-testid="reject"]')!.click();
    fixture.detectChanges();
    return { reject, open, el };
  }

  it('Reject goes through the confirm dialog and calls the API once confirmed', () => {
    const { reject, open } = setup(true);
    expect(open).toHaveBeenCalledTimes(1);
    expect(reject).toHaveBeenCalledWith('c1', 'Not covered');
  });

  it('Reject does nothing when the dialog is cancelled', () => {
    const { reject, open } = setup(false);
    expect(open).toHaveBeenCalledTimes(1);
    expect(reject).not.toHaveBeenCalled();
  });
});

describe('OfficerClaimDetailComponent route reuse', () => {
  it('loads the new claim when only the :id param changes', () => {
    const params = new BehaviorSubject(convertToParamMap({ id: 'c1' }));
    const get = vi.fn((id: string) => of({ ...claim, summary: { ...claim.summary, id, reference: `CLM-${id}` } }));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ClaimsApiService, useValue: { get } },
        { provide: OfficerApiService, useValue: {} },
        { provide: AuthService, useValue: { user: signal({ id: 'me', email: 'o@x', displayName: 'Olivia Officer', role: 'ClaimsOfficer' }) } },
        { provide: ActivatedRoute, useValue: { paramMap: params } },
      ],
    });
    const fixture = TestBed.createComponent(OfficerClaimDetailComponent);
    fixture.detectChanges();
    const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text()).toContain('CLM-c1');

    params.next(convertToParamMap({ id: 'c2' }));
    fixture.detectChanges();
    expect(get).toHaveBeenLastCalledWith('c2');
    expect(text()).toContain('CLM-c2');
    expect(text()).not.toContain('CLM-c1');
  });
});
