import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimType, Market, PropertyDamageType, SubmitClaimRequest } from '../../core/api/api-types';
import { problemMessage } from '../../shared/problem';

export const MARKETS: Market[] = ['UK', 'IE', 'FR', 'DE', 'ES', 'NL'];
export const DAMAGE_TYPES: PropertyDamageType[] = ['Fire', 'Flood', 'Theft', 'Storm', 'Other'];

/** Positive amount with at most 2 decimal places. */
export function moneyValidator(control: AbstractControl): ValidationErrors | null {
  const v = control.value as number | null;
  if (v === null || v === undefined || (v as unknown) === '') return null; // `required` handles empty
  if (!(v > 0)) return { positive: true };
  return /^\d+(\.\d{1,2})?$/.test(String(v)) ? null : { decimals: true };
}

function todayIso(): string {
  const d = new Date();
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
}

/** Incident date ('YYYY-MM-DD') must not be after today; ISO strings compare lexicographically. */
export function notFutureValidator(control: AbstractControl): ValidationErrors | null {
  const v = control.value as string;
  return v && v > todayIso() ? { future: true } : null;
}

@Component({
  selector: 'app-new-claim',
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatCheckboxModule, MatFormFieldModule,
    MatInputModule, MatSelectModule, MatButtonToggleModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>New claim</h1>
    <form [formGroup]="form" (ngSubmit)="submit()" class="form">
      <mat-button-toggle-group formControlName="type" aria-label="Claim type">
        <mat-button-toggle value="Motor">Motor</mat-button-toggle>
        <mat-button-toggle value="Property">Property</mat-button-toggle>
      </mat-button-toggle-group>

      <mat-form-field>
        <mat-label>Market</mat-label>
        <mat-select formControlName="market">
          @for (m of markets; track m) {
            <mat-option [value]="m">{{ m }}</mat-option>
          }
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Policy number</mat-label>
        <input matInput formControlName="policyNumber" />
        @if (form.controls.policyNumber.hasError('required')) { <mat-error>Required</mat-error> }
      </mat-form-field>
      <mat-form-field>
        <mat-label>Incident date</mat-label>
        <input matInput type="date" formControlName="incidentDate" [max]="today" />
        @if (form.controls.incidentDate.hasError('future')) {
          <mat-error>Incident date cannot be in the future</mat-error>
        } @else if (form.controls.incidentDate.hasError('required')) {
          <mat-error>Required</mat-error>
        }
      </mat-form-field>
      <mat-form-field>
        <mat-label>Claimed amount</mat-label>
        <input matInput type="number" step="0.01" min="0" formControlName="claimedAmount" />
        @if (form.controls.claimedAmount.hasError('decimals')) {
          <mat-error>At most 2 decimal places</mat-error>
        } @else if (form.controls.claimedAmount.invalid) {
          <mat-error>Enter an amount greater than 0</mat-error>
        }
      </mat-form-field>
      <mat-form-field>
        <mat-label>Description</mat-label>
        <textarea matInput rows="4" formControlName="description"></textarea>
        @if (form.controls.description.invalid) { <mat-error>Required</mat-error> }
      </mat-form-field>

      @if (form.controls.type.value === 'Motor') {
        <div formGroupName="motor" class="group">
          <mat-form-field>
            <mat-label>Vehicle registration</mat-label>
            <input matInput formControlName="vehicleRegistration" />
            <mat-error>Required</mat-error>
          </mat-form-field>
          <mat-checkbox formControlName="thirdPartyInvolved">Third party involved</mat-checkbox>
        </div>
      } @else {
        <div formGroupName="property" class="group">
          <mat-form-field>
            <mat-label>Property address</mat-label>
            <input matInput formControlName="propertyAddress" />
            <mat-error>Required</mat-error>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Damage type</mat-label>
            <mat-select formControlName="damageType">
              @for (d of damageTypes; track d) {
                <mat-option [value]="d">{{ d }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
        </div>
      }

      @if (error()) {
        <p role="alert" class="error">{{ error() }}</p>
      }
      <div class="actions">
        <a mat-button routerLink="..">Cancel</a>
        <button mat-flat-button type="submit" [disabled]="submitting()">Submit claim</button>
      </div>
    </form>
  `,
  styles: `
    .form { display: flex; flex-direction: column; max-width: 520px; gap: 8px; }
    .group { display: flex; flex-direction: column; }
    .actions { display: flex; gap: 8px; justify-content: flex-end; }
    .error { color: #b71c1c; }
  `,
})
export class NewClaimComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(ClaimsApiService);
  private readonly router = inject(Router);

  protected readonly markets = MARKETS;
  protected readonly damageTypes = DAMAGE_TYPES;
  protected readonly today = todayIso();
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);

  readonly form = this.fb.group({
    type: this.fb.control<ClaimType>('Motor'),
    market: this.fb.control<Market>('UK', Validators.required),
    policyNumber: ['', [Validators.required, Validators.maxLength(64)]],
    incidentDate: ['', [Validators.required, notFutureValidator]],
    description: ['', [Validators.required, Validators.maxLength(4000)]],
    claimedAmount: this.fb.control<number>(null as unknown as number, [Validators.required, moneyValidator]),
    motor: this.fb.group({
      vehicleRegistration: ['', Validators.required],
      thirdPartyInvolved: false,
    }),
    property: this.fb.group({
      propertyAddress: ['', Validators.required],
      damageType: this.fb.control<PropertyDamageType>('Fire', Validators.required),
    }),
  });

  constructor() {
    this.syncGroups(this.form.controls.type.value);
    this.form.controls.type.valueChanges.subscribe((t) => this.syncGroups(t));
  }

  /** Only the group matching the selected type takes part in validation. */
  private syncGroups(type: ClaimType): void {
    const { motor, property } = this.form.controls;
    if (type === 'Motor') {
      motor.enable();
      property.disable();
    } else {
      property.enable();
      motor.disable();
    }
  }

  submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.submitting()) return;
    const v = this.form.getRawValue();
    const req: SubmitClaimRequest = {
      type: v.type,
      market: v.market,
      policyNumber: v.policyNumber.trim(),
      incidentDate: v.incidentDate, // 'YYYY-MM-DD' straight from the date input, no timezone conversion
      description: v.description.trim(),
      claimedAmount: v.claimedAmount,
      motor: v.type === 'Motor' ? { ...v.motor, vehicleRegistration: v.motor.vehicleRegistration.trim() } : null,
      property: v.type === 'Property' ? { ...v.property, propertyAddress: v.property.propertyAddress.trim() } : null,
    };
    this.submitting.set(true);
    this.error.set(null);
    this.api.submit(req).subscribe({
      next: (c) => void this.router.navigate(['/claimant', c.summary.id]),
      error: (e) => {
        this.submitting.set(false);
        this.error.set(problemMessage(e));
      },
    });
  }
}
