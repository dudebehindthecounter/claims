import { DatePipe, DecimalPipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Subscription, exhaustMap, retry, take, takeWhile, throwError, timeout, timer } from 'rxjs';
import { ClaimDetail, DocumentDto, InformationRequest } from '../../core/api/api-types';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { saveBlob } from '../../shared/download';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { TimelineComponent } from '../../shared/timeline.component';

export const POLL_INTERVAL_MS = 3000;
export const MAX_POLLS = 20;
export const POLL_TIMEOUT_MS = 10_000;
export const MAX_UPLOAD_BYTES = 10 * 1024 * 1024;
const ALLOWED_EXTENSIONS = ['.pdf', '.jpg', '.jpeg', '.png'];

@Component({
  selector: 'app-claim-detail',
  imports: [
    RouterLink, GbpPipe, DatePipe, DecimalPipe, MatButtonModule, MatFormFieldModule, MatInputModule,
    MatProgressBarModule, StatusChipComponent, TimelineComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a mat-button routerLink="..">&larr; My claims</a>
    @if (error()) {
      <p role="alert" class="error">{{ error() }}</p>
    }
    @if (claim(); as c) {
      <header class="head">
        <h1>{{ c.summary.reference }}</h1>
        <app-status-chip [status]="c.summary.status" />
        <span class="priority">
          @if (assessing()) {
            Assessing your claim…
          } @else if (c.summary.priority === 'Unassessed') {
            Assessment is taking longer than expected
          } @else {
            Priority: {{ c.summary.priority }}
          }
        </span>
      </header>
      @if (assessing()) {
        <mat-progress-bar mode="indeterminate" aria-label="Assessing your claim" />
      }

      <section>
        <h2>Summary</h2>
        <dl>
          <dt>Type</dt><dd>{{ c.summary.type }} ({{ c.summary.market }})</dd>
          <dt>Policy number</dt><dd>{{ c.policyNumber }}</dd>
          <dt>Incident date</dt><dd>{{ c.incidentDate }}</dd>
          <dt>Claimed amount</dt><dd>{{ c.summary.claimedAmount | gbp }}</dd>
          @if (c.settledAmount !== null) {
            <dt>Settled amount</dt><dd>{{ c.settledAmount | gbp }}</dd>
          }
          @if (c.decisionNotes) {
            <dt>Decision notes</dt><dd>{{ c.decisionNotes }}</dd>
          }
          <dt>Description</dt><dd>{{ c.description }}</dd>
          @if (c.motor; as m) {
            <dt>Vehicle</dt><dd>{{ m.vehicleRegistration }}{{ m.thirdPartyInvolved ? ' (third party involved)' : '' }}</dd>
          }
          @if (c.property; as p) {
            <dt>Property</dt><dd>{{ p.propertyAddress }} ({{ p.damageType }})</dd>
          }
        </dl>
      </section>

      @if (isOpen() && openRequests().length) {
        <section>
          <h2>Information requested</h2>
          @for (r of openRequests(); track r.id) {
            <div class="request">
              <p><strong>{{ r.question }}</strong> <small>{{ r.requestedAt | date: 'medium' }}</small></p>
              <mat-form-field class="full">
                <mat-label>Your response</mat-label>
                <textarea matInput rows="3" #ta></textarea>
              </mat-form-field>
              <button mat-flat-button type="button" [disabled]="busy() || !ta.value.trim()" (click)="respond(r, ta.value)">
                Send response
              </button>
            </div>
          }
        </section>
      }

      <section>
        <h2>Documents</h2>
        <ul>
          @for (d of c.documents; track d.id) {
            <li>
              <a href="#" (click)="download($event, d)">{{ d.fileName }}</a>
              <small>({{ d.sizeBytes / 1024 | number: '1.0-0' }} KB)</small>
            </li>
          } @empty {
            <li>No documents uploaded.</li>
          }
        </ul>
        @if (isOpen()) {
          <label>
            Upload a document (PDF, JPEG or PNG, max 10 MB)
            <input type="file" accept=".pdf,.jpg,.jpeg,.png" (change)="upload($event)" [disabled]="busy()" />
          </label>
        }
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
    .error { color: #b71c1c; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 4px 16px; }
    dt { font-weight: 500; }
    dd { margin: 0; }
  `,
})
export class ClaimDetailComponent {
  private readonly api = inject(ClaimsApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  protected readonly claim = signal<ClaimDetail | null>(null);
  protected readonly actionError = signal<string | null>(null);
  private readonly pollError = signal<string | null>(null);
  protected readonly error = computed(() => this.actionError() ?? this.pollError());
  protected readonly busy = signal(false);
  private readonly pollExhausted = signal(false);
  private readonly pollFailed = signal(false);

  protected readonly assessing = computed(
    () => this.claim()?.summary.priority === 'Unassessed' && !this.pollExhausted() && !this.pollFailed(),
  );
  // UI convenience only (the server stays authoritative): a closed claim accepts no responses or documents.
  protected readonly isOpen = computed(() => {
    const status = this.claim()?.summary.status;
    return status !== undefined && status !== 'Settled' && status !== 'Rejected';
  });
  protected readonly openRequests = computed<InformationRequest[]>(
    () => this.claim()?.informationRequests.filter((r) => r.response === null && r.cancelledAt === null) ?? [],
  );

  private pollSub?: Subscription;

  constructor() {
    this.startPolling();
  }

  /** Re-fetches every 3 s while Unassessed; stops on destroy, on the first assessed result, or after MAX_POLLS. */
  private startPolling(): void {
    this.pollSub?.unsubscribe();
    this.pollExhausted.set(false);
    this.pollFailed.set(false);
    this.pollSub = timer(0, POLL_INTERVAL_MS)
      .pipe(
        take(MAX_POLLS),
        // exhaustMap: a new tick must not cancel an in-flight request while it is being retried
        exhaustMap(() =>
          this.api.get(this.id).pipe(
            timeout(POLL_TIMEOUT_MS),
            // retry only transient failures (network, 5xx, timeout), never 4xx
            retry({
              count: 3,
              delay: (e) => (isTransient(e) ? timer(POLL_INTERVAL_MS) : throwError(() => e)),
            }),
          ),
        ),
        takeWhile((c) => c.summary.priority === 'Unassessed', true),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (c) => {
          this.claim.set(c);
          this.pollError.set(null);
        },
        complete: () => {
          if (this.claim()?.summary.priority === 'Unassessed') this.pollExhausted.set(true);
        },
        error: (e) => {
          this.pollFailed.set(true);
          this.pollError.set(problemMessage(e, "Couldn't refresh the claim. Reload the page to check its status."));
        },
      });
  }

  private refetch(): void {
    this.api.get(this.id).subscribe({
      next: (c) => this.claim.set(c),
      error: (e) => this.actionError.set(problemMessage(e)),
    });
  }

  private fail(e: unknown): void {
    this.busy.set(false);
    this.actionError.set(problemMessage(e));
    // a conflict means our view is stale: show the current state
    if ((e as { status?: number }).status === 409) this.refetch();
  }

  protected respond(r: InformationRequest, text: string): void {
    if (!text.trim()) return;
    this.busy.set(true);
    this.actionError.set(null);
    this.api.respond(this.id, r.id, text.trim()).subscribe({
      next: (c) => {
        this.claim.set(c);
        this.busy.set(false);
      },
      error: (e) => this.fail(e),
    });
  }

  protected upload(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const problem = this.checkFile(file);
    if (problem) {
      this.actionError.set(problem);
      input.value = '';
      return;
    }
    this.busy.set(true);
    this.actionError.set(null);
    this.api.upload(this.id, file).subscribe({
      next: () => {
        input.value = '';
        this.busy.set(false);
        this.refetch();
      },
      error: (e) => {
        input.value = '';
        this.fail(e);
      },
    });
  }

  /** UX pre-check only; the server stays authoritative. */
  private checkFile(file: File): string | null {
    const name = file.name.toLowerCase();
    if (!ALLOWED_EXTENSIONS.some((x) => name.endsWith(x))) return 'Only PDF, JPEG or PNG files are accepted.';
    if (file.size > MAX_UPLOAD_BYTES) return 'The file is larger than 10 MB.';
    return null;
  }

  protected download(event: Event, d: DocumentDto): void {
    event.preventDefault();
    this.api.download(this.id, d.id).subscribe({
      next: (blob) => saveBlob(blob, d.fileName),
      error: (e) => this.actionError.set(problemMessage(e, 'Could not download the document.')),
    });
  }
}

function isTransient(e: unknown): boolean {
  const status = (e as { status?: number }).status;
  return status === undefined || status === 0 || status >= 500;
}
