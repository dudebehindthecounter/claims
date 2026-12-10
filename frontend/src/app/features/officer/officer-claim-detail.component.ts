import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Observable } from 'rxjs';
import { ClaimDetail, DocumentDto } from '../../core/api/api-types';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { OfficerApiService } from '../../core/api/officer-api.service';
import { AuthService } from '../../core/auth/auth.service';
import { moneyValidator } from '../../shared/money';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { TimelineComponent } from '../../shared/timeline.component';

@Component({
  selector: 'app-officer-claim-detail',
  imports: [
    RouterLink, CurrencyPipe, DecimalPipe, ReactiveFormsModule, MatButtonModule, MatFormFieldModule,
    MatInputModule, StatusChipComponent, TimelineComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a mat-button routerLink="/officer">&larr; Queue</a>
    @if (error()) { <p role="alert" class="error">{{ error() }}</p> }
    @if (claim(); as c) {
      <header class="head">
        <h1>{{ c.summary.reference }}</h1>
        <app-status-chip [status]="c.summary.status" />
        <span>Priority: {{ c.summary.priority }}</span>
        <span>Assigned: {{ c.summary.assignedOfficerName ?? 'Unassigned' }}</span>
      </header>

      <section>
        <h2>Summary</h2>
        <dl>
          <dt>Type</dt><dd>{{ c.summary.type }} ({{ c.summary.market }})</dd>
          <dt>Policy number</dt><dd>{{ c.policyNumber }}</dd>
          <dt>Incident date</dt><dd>{{ c.incidentDate }}</dd>
          <dt>Claimed amount</dt><dd>{{ c.summary.claimedAmount | currency: 'GBP' : 'symbol' : '1.2-2' : 'en-GB' }}</dd>
          <dt>Reserve</dt><dd>{{ c.summary.reserve | currency: 'GBP' : 'symbol' : '1.2-2' : 'en-GB' }}</dd>
          @if (c.settledAmount !== null) {
            <dt>Settled amount</dt><dd>{{ c.settledAmount | currency: 'GBP' : 'symbol' : '1.2-2' : 'en-GB' }}</dd>
          }
          @if (c.decisionNotes) { <dt>Decision notes</dt><dd>{{ c.decisionNotes }}</dd> }
          <dt>Description</dt><dd>{{ c.description }}</dd>
          @if (c.motor; as m) {
            <dt>Vehicle</dt><dd>{{ m.vehicleRegistration }}{{ m.thirdPartyInvolved ? ' (third party involved)' : '' }}</dd>
          }
          @if (c.property; as p) { <dt>Property</dt><dd>{{ p.propertyAddress }} ({{ p.damageType }})</dd> }
        </dl>
      </section>

      <section>
        <h2>Actions</h2>
        @if (canPickup()) {
          <button mat-flat-button type="button" data-testid="pickup" [disabled]="busy()" (click)="run(api.pickup(id))">Pick up</button>
        }
        @if (canRequestInfo()) {
          <form (ngSubmit)="submitInfo()" class="action">
            <mat-form-field class="full"><mat-label>Question for the claimant</mat-label>
              <textarea matInput rows="2" [formControl]="infoForm.controls.question"></textarea></mat-form-field>
            <button mat-stroked-button type="submit" data-testid="request-info" [disabled]="busy() || infoForm.invalid">Request information</button>
          </form>
        }
        @if (canReserve()) {
          <form (ngSubmit)="submitReserve()" class="action">
            <mat-form-field><mat-label>Reserve (GBP)</mat-label>
              <input matInput type="number" step="0.01" [formControl]="reserveForm.controls.amount" />
              @if (reserveForm.controls.amount.hasError('required')) { <mat-error>Amount is required</mat-error> }
              @if (reserveForm.controls.amount.hasError('positive')) { <mat-error>Cannot be negative</mat-error> }
              @if (reserveForm.controls.amount.hasError('decimals')) { <mat-error>At most 2 decimal places</mat-error> }
            </mat-form-field>
            <button mat-stroked-button type="submit" data-testid="reserve" [disabled]="busy() || reserveForm.invalid">Adjust reserve</button>
          </form>
        }
        @if (canSettle()) {
          <form (ngSubmit)="submitSettle()" class="action">
            <mat-form-field><mat-label>Settlement (GBP)</mat-label>
              <input matInput type="number" step="0.01" [formControl]="settleForm.controls.amount" />
              @if (settleForm.controls.amount.hasError('required')) { <mat-error>Amount is required</mat-error> }
              @if (settleForm.controls.amount.hasError('positive')) { <mat-error>Must be greater than 0</mat-error> }
              @if (settleForm.controls.amount.hasError('decimals')) { <mat-error>At most 2 decimal places</mat-error> }
              @if (settleForm.controls.amount.hasError('max')) { <mat-error>Cannot exceed the claimed amount</mat-error> }
            </mat-form-field>
            <mat-form-field class="full"><mat-label>Notes</mat-label>
              <input matInput [formControl]="settleForm.controls.notes" /></mat-form-field>
            <button mat-flat-button type="submit" data-testid="settle" [disabled]="busy() || settleForm.invalid">Settle</button>
          </form>
        }
        @if (canReject()) {
          <form (ngSubmit)="submitReject()" class="action">
            <mat-form-field class="full"><mat-label>Rejection reason</mat-label>
              <textarea matInput rows="2" [formControl]="rejectForm.controls.reason"></textarea></mat-form-field>
            <button mat-stroked-button type="submit" data-testid="reject" [disabled]="busy() || rejectForm.invalid">Reject</button>
          </form>
        }
        @if (!canPickup() && !canRequestInfo() && !canReserve() && !canSettle() && !canReject()) {
          <p>No actions available for this claim.</p>
        }
      </section>

      <section>
        <h2>Information requests</h2>
        <ul>
          @for (r of c.informationRequests; track r.id) {
            <li><strong>{{ r.question }}</strong> — {{ r.response ?? 'awaiting response' }}</li>
          } @empty { <li>None.</li> }
        </ul>
      </section>

      <section>
        <h2>Documents</h2>
        <ul>
          @for (d of c.documents; track d.id) {
            <li><a href="#" (click)="download($event, d)">{{ d.fileName }}</a>
              <small>({{ d.sizeBytes / 1024 | number: '1.0-0' }} KB)</small></li>
          } @empty { <li>No documents.</li> }
        </ul>
      </section>

      <section>
        <h2>Timeline</h2>
        <app-timeline [entries]="c.timeline" />
      </section>
    } @else if (!error()) {
      <p>Loading…</p>
    }
  `,
  styles: `
    .head { display: flex; align-items: center; gap: 16px; }
    .full { width: 100%; max-width: 520px; }
    .action { display: flex; flex-direction: column; align-items: flex-start; margin: 12px 0; }
    .error { color: #b71c1c; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 4px 16px; }
    dt { font-weight: 500; }
    dd { margin: 0; }
  `,
})
export class OfficerClaimDetailComponent {
  protected readonly api = inject(OfficerApiService);
  private readonly claimsApi = inject(ClaimsApiService);
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  protected readonly claim = signal<ClaimDetail | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);

  // UI convenience only: these mirror the domain rules; the server stays authoritative.
  private readonly mine = computed(() => {
    const c = this.claim()?.summary;
    const me = this.auth.user()?.id;
    return !!c && !!me && c.assignedOfficerId === me;
  });
  private readonly status = computed(() => this.claim()?.summary.status);
  protected readonly canPickup = computed(
    () => this.status() === 'Submitted' && this.claim()?.summary.assignedOfficerId === null,
  );
  protected readonly canRequestInfo = computed(
    () => this.mine() && (this.status() === 'UnderReview' || this.status() === 'InformationRequested'),
  );
  protected readonly canReserve = computed(
    () => this.mine() && this.status() !== 'Settled' && this.status() !== 'Rejected',
  );
  protected readonly canSettle = computed(() => this.mine() && this.status() === 'UnderReview');
  protected readonly canReject = computed(
    () => this.mine() && (this.status() === 'UnderReview' || this.status() === 'InformationRequested'),
  );

  protected readonly infoForm = this.fb.group({ question: ['', [Validators.required, this.notBlank]] });
  protected readonly reserveForm = this.fb.group({ amount: this.fb.control<number>(null as unknown as number, [Validators.required, moneyValidator({ allowZero: true })]) });
  protected readonly settleForm = this.fb.group({
    amount: this.fb.control<number>(null as unknown as number, [Validators.required, moneyValidator()]),
    notes: [''],
  });
  protected readonly rejectForm = this.fb.group({ reason: ['', [Validators.required, this.notBlank]] });

  constructor() {
    this.refetch();
  }

  private notBlank(c: { value: string }) {
    return c.value?.trim() ? null : { blank: true };
  }

  private refetch(): void {
    this.claimsApi.get(this.id).subscribe({
      next: (c) => {
        this.claim.set(c);
        this.applyLimits(c);
      },
      error: (e) => this.error.set(problemMessage(e, "Couldn't load the claim.")),
    });
  }

  /** Settlement may not exceed the claimed amount (server re-checks). */
  private applyLimits(c: ClaimDetail): void {
    const ctrl = this.settleForm.controls.amount;
    ctrl.setValidators([Validators.required, moneyValidator(), Validators.max(c.summary.claimedAmount)]);
    ctrl.updateValueAndValidity();
  }

  protected run(call: Observable<ClaimDetail>): void {
    this.busy.set(true);
    this.error.set(null);
    call.subscribe({
      next: (c) => {
        this.claim.set(c);
        this.applyLimits(c);
        this.busy.set(false);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(problemMessage(e));
        // a conflict means our view is stale: show the current state
        if ((e as { status?: number }).status === 409) this.refetch();
      },
    });
  }

  protected submitInfo(): void {
    if (this.infoForm.invalid) return;
    this.run(this.api.requestInfo(this.id, this.infoForm.getRawValue().question.trim()));
    this.infoForm.reset();
  }

  protected submitReserve(): void {
    if (this.reserveForm.invalid) return;
    this.run(this.api.adjustReserve(this.id, this.reserveForm.getRawValue().amount));
  }

  protected submitSettle(): void {
    if (this.settleForm.invalid) return;
    const v = this.settleForm.getRawValue();
    this.run(this.api.settle(this.id, v.amount, v.notes.trim() || undefined));
  }

  protected submitReject(): void {
    if (this.rejectForm.invalid) return;
    this.run(this.api.reject(this.id, this.rejectForm.getRawValue().reason.trim()));
  }

  protected download(event: Event, d: DocumentDto): void {
    event.preventDefault();
    this.claimsApi.download(this.id, d.id).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = d.fileName;
        a.click();
        URL.revokeObjectURL(url);
      },
      error: (e) => this.error.set(problemMessage(e, 'Could not download the document.')),
    });
  }
}
