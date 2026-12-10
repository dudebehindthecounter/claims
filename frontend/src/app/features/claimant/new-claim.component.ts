import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimType, Market, PropertyDamageType, SubmitClaimRequest } from '../../core/api/api-types';
import { DAMAGE_TYPES, MARKETS } from '../../shared/constants';
import { moneyValidator } from '../../shared/money';
import { problemMessage } from '../../shared/problem';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { ToastService } from '../../shared/toast.service';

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
    ReactiveFormsModule, RouterLink, MatButtonModule, MatCheckboxModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatProgressBarModule, MatSelectModule, PageHeaderComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './new-claim.component.html',
  styleUrl: './new-claim.component.scss',
})
export class NewClaimComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(ClaimsApiService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  protected readonly markets = MARKETS;
  protected readonly damageTypes = DAMAGE_TYPES;
  protected readonly today = todayIso();
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly types: { value: ClaimType; icon: string; title: string; hint: string }[] = [
    { value: 'Motor', icon: 'directions_car', title: 'Motor', hint: 'An accident, damage or theft involving your vehicle' },
    { value: 'Property', icon: 'home', title: 'Property', hint: 'Fire, flood, storm, theft or other damage to your home' },
  ];

  readonly form = this.fb.group({
    type: this.fb.control<ClaimType>('Motor'),
    market: this.fb.control<Market>('UK', Validators.required),
    policyNumber: ['', [Validators.required, Validators.maxLength(64)]],
    incidentDate: ['', [Validators.required, notFutureValidator]],
    description: ['', [Validators.required, Validators.maxLength(4000)]],
    claimedAmount: this.fb.control<number>(null as unknown as number, [Validators.required, moneyValidator()]),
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
      next: (c) => {
        this.toast.success('Claim submitted');
        void this.router.navigate(['/claimant', c.summary.id]);
      },
      error: (e) => {
        this.submitting.set(false);
        this.error.set(problemMessage(e));
      },
    });
  }
}
