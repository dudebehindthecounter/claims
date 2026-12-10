import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { NewClaimComponent } from './new-claim.component';

function create() {
  TestBed.configureTestingModule({
    imports: [NewClaimComponent],
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
  });
  return TestBed.createComponent(NewClaimComponent).componentInstance;
}

const base = {
  market: 'UK' as const,
  policyNumber: 'P-1',
  incidentDate: '2026-01-02',
  description: 'Something happened',
  claimedAmount: 100,
};

describe('NewClaimComponent', () => {
  it('form invalid when property type selected without address', () => {
    const c = create();
    c.form.patchValue({ ...base, type: 'Property' });
    c.form.controls.property.patchValue({ propertyAddress: '', damageType: 'Fire' });
    expect(c.form.valid).toBe(false);
    c.form.controls.property.patchValue({ propertyAddress: '1 High St' });
    expect(c.form.valid).toBe(true);
  });

  it('form rejects 3-decimal amount', () => {
    const c = create();
    c.form.patchValue({ ...base, type: 'Motor' });
    c.form.controls.motor.patchValue({ vehicleRegistration: 'AB12 CDE' });
    expect(c.form.valid).toBe(true);
    c.form.controls.claimedAmount.setValue(10.123);
    expect(c.form.controls.claimedAmount.valid).toBe(false);
    c.form.controls.claimedAmount.setValue(10.12);
    expect(c.form.controls.claimedAmount.valid).toBe(true);
    c.form.controls.claimedAmount.setValue(0);
    expect(c.form.controls.claimedAmount.valid).toBe(false);
  });

  it('rejects an incident date in the future', () => {
    const c = create();
    c.form.controls.incidentDate.setValue('2999-01-01');
    expect(c.form.controls.incidentDate.valid).toBe(false);
  });
});
