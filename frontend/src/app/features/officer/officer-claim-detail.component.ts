import { DatePipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Observable, distinctUntilChanged, map } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ClaimDetail, DocumentDto } from '../../core/api/api-types';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { OfficerApiService } from '../../core/api/officer-api.service';
import { AuthService } from '../../core/auth/auth.service';
import { moneyValidator } from '../../shared/money';
import { saveBlob } from '../../shared/download';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { PriorityBadgeComponent } from '../../shared/priority-badge.component';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { SkeletonComponent } from '../../shared/skeleton.component';
import { TimelineComponent } from '../../shared/timeline.component';
import { ToastService } from '../../shared/toast.service';
import { confirmAction } from '../../shared/confirm-dialog.component';
import { AgePipe, FileSizePipe, RelativeTimePipe } from '../../shared/format.pipes';
import { CLAIM_TYPE_ICONS, initials, isOpenStatus, isOverSla } from '../../shared/format';
import { fileIcon } from '../../shared/file-icon';

@Component({
  selector: 'app-officer-claim-detail',
  imports: [
    GbpPipe, DatePipe, AgePipe, FileSizePipe, RelativeTimePipe, ReactiveFormsModule, MatButtonModule, MatFormFieldModule,
    MatIconModule, MatInputModule, MatProgressBarModule, StatusChipComponent, PriorityBadgeComponent, PageHeaderComponent,
    SkeletonComponent, TimelineComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './officer-claim-detail.component.html',
  styleUrl: './officer-claim-detail.component.scss',
})
export class OfficerClaimDetailComponent {
  protected readonly api = inject(OfficerApiService);
  private readonly claimsApi = inject(ClaimsApiService);
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly toast = inject(ToastService);
  private readonly gbp = new GbpPipe();
  private readonly route = inject(ActivatedRoute);
  /** Current claim id; the route is reused when only :id changes (e.g. opening a notification). */
  private id = '';

  protected readonly claim = signal<ClaimDetail | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);

  // UI convenience only: these mirror the domain rules; the server stays authoritative.
  private readonly mine = computed(() => {
    const c = this.claim()?.summary;
    const me = this.auth.user()?.id;
    return !!c && !!me && c.assignedOfficerId === me;
  });
  protected readonly isMine = this.mine;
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
  protected readonly overSla = computed(() => {
    const s = this.claim()?.summary;
    return !!s && isOverSla(s);
  });
  protected readonly noActionReason = computed(() => {
    const s = this.claim()?.summary;
    if (!s) return '';
    if (!isOpenStatus(s.status)) return 'This claim is closed. No further actions are available.';
    if (s.assignedOfficerId && !this.mine()) return `Assigned to ${s.assignedOfficerName ?? 'another officer'}. Only the assigned officer can act on it.`;
    return 'No actions available for this claim.';
  });

  protected readonly infoForm = this.fb.group({ question: ['', [Validators.required, this.notBlank]] });
  protected readonly reserveForm = this.fb.group({ amount: this.fb.control<number>(null as unknown as number, [Validators.required, moneyValidator({ allowZero: true })]) });
  protected readonly settleForm = this.fb.group({
    amount: this.fb.control<number>(null as unknown as number, [Validators.required, moneyValidator()]),
    notes: [''],
  });
  protected readonly rejectForm = this.fb.group({ reason: ['', [Validators.required, this.notBlank]] });

  constructor() {
    this.route.paramMap
      .pipe(
        map((p) => p.get('id') ?? ''),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe((id) => this.load(id));
  }

  /** Shows the claim for `id` from scratch, with empty action forms. */
  private load(id: string): void {
    this.id = id;
    this.claim.set(null);
    this.error.set(null);
    this.busy.set(false);
    for (const f of [this.infoForm, this.reserveForm, this.settleForm, this.rejectForm]) f.reset();
    this.refetch();
  }

  /** Ignores late responses for a claim we have navigated away from. */
  private accept(c: ClaimDetail): boolean {
    if (c.summary.id !== this.id) return false;
    this.claim.set(c);
    this.applyLimits(c);
    return true;
  }

  private notBlank(c: { value: string }) {
    return c.value?.trim() ? null : { blank: true };
  }

  private refetch(): void {
    this.claimsApi.get(this.id).subscribe({
      next: (c) => this.accept(c),
      error: (e) => this.error.set(problemMessage(e, "Couldn't load the claim.")),
    });
  }

  /** Settlement may not exceed the claimed amount (server re-checks). */
  private applyLimits(c: ClaimDetail): void {
    const ctrl = this.settleForm.controls.amount;
    ctrl.setValidators([Validators.required, moneyValidator(), Validators.max(c.summary.claimedAmount)]);
    ctrl.updateValueAndValidity();
  }

  protected run(call: Observable<ClaimDetail>, onSuccess?: () => void, successMessage?: string): void {
    this.busy.set(true);
    this.error.set(null);
    call.subscribe({
      next: (c) => {
        this.busy.set(false);
        if (!this.accept(c)) return;
        onSuccess?.();
        if (successMessage) this.toast.success(successMessage);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(problemMessage(e));
        // a conflict means our view is stale: show the current state
        if ((e as { status?: number }).status === 409) this.refetch();
      },
    });
  }

  protected pickup(): void {
    this.run(this.api.pickup(this.id), undefined, 'Claim picked up');
  }

  protected submitInfo(): void {
    if (this.infoForm.invalid) return;
    // keep the question on failure so it can be retried
    this.run(this.api.requestInfo(this.id, this.infoForm.getRawValue().question.trim()), () => this.infoForm.reset(), 'Information requested from the claimant');
  }

  protected submitReserve(): void {
    if (this.reserveForm.invalid) return;
    this.run(this.api.adjustReserve(this.id, this.reserveForm.getRawValue().amount), undefined, 'Reserve updated');
  }

  /** Settle and Reject close the claim, so both go through a confirm dialog first. */
  protected submitSettle(): void {
    if (this.settleForm.invalid) return;
    const v = this.settleForm.getRawValue();
    const notes = v.notes.trim();
    const details = [
      { label: 'Settlement', value: this.gbp.transform(v.amount) },
      { label: 'Claimed', value: this.gbp.transform(this.claim()?.summary.claimedAmount) },
      ...(notes ? [{ label: 'Notes', value: notes }] : []),
    ];
    confirmAction(this.dialog, {
      title: `Settle ${this.claim()?.summary.reference ?? 'claim'}?`,
      message: 'This closes the claim and notifies the claimant. It cannot be undone.',
      details,
      confirmLabel: 'Settle claim',
    }).subscribe((ok) => {
      if (ok) this.run(this.api.settle(this.id, v.amount, notes || undefined), () => this.settleForm.reset(), 'Claim settled');
    });
  }

  protected submitReject(): void {
    if (this.rejectForm.invalid) return;
    const reason = this.rejectForm.getRawValue().reason.trim();
    confirmAction(this.dialog, {
      title: `Reject ${this.claim()?.summary.reference ?? 'claim'}?`,
      message: 'This closes the claim and sends the reason to the claimant. It cannot be undone.',
      details: [{ label: 'Reason', value: reason }],
      confirmLabel: 'Reject claim',
      tone: 'danger',
    }).subscribe((ok) => {
      if (ok) this.run(this.api.reject(this.id, reason), () => this.rejectForm.reset(), 'Claim rejected');
    });
  }

  protected download(event: Event, d: DocumentDto): void {
    event.preventDefault();
    this.claimsApi.download(this.id, d.id).subscribe({
      next: (blob) => saveBlob(blob, d.fileName),
      error: (e) => this.error.set(problemMessage(e, 'Could not download the document.')),
    });
  }

  protected typeIcon(type: string): string {
    return CLAIM_TYPE_ICONS[type] ?? 'description';
  }

  protected fileIcon(d: DocumentDto): string {
    return fileIcon(d);
  }

  protected initialsOf(name: string): string {
    return initials(name);
  }
}
