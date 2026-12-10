import { DatePipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Subscription, distinctUntilChanged, exhaustMap, map, retry, take, takeWhile, throwError, timeout, timer } from 'rxjs';
import { ClaimDetail, DocumentDto, InformationRequest } from '../../core/api/api-types';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { saveBlob } from '../../shared/download';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { PriorityBadgeComponent } from '../../shared/priority-badge.component';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { SkeletonComponent } from '../../shared/skeleton.component';
import { TimelineComponent } from '../../shared/timeline.component';
import { ToastService } from '../../shared/toast.service';
import { AgePipe, FileSizePipe, RelativeTimePipe } from '../../shared/format.pipes';
import { CLAIM_TYPE_ICONS, initials, isOpenStatus } from '../../shared/format';
import { fileIcon } from '../../shared/file-icon';

export const POLL_INTERVAL_MS = 3000;
export const MAX_POLLS = 20;
export const POLL_TIMEOUT_MS = 10_000;
export const MAX_UPLOAD_BYTES = 10 * 1024 * 1024;
const ALLOWED_EXTENSIONS = ['.pdf', '.jpg', '.jpeg', '.png'];

@Component({
  selector: 'app-claim-detail',
  imports: [
    GbpPipe, DatePipe, AgePipe, FileSizePipe, RelativeTimePipe, MatButtonModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatProgressBarModule, StatusChipComponent, PriorityBadgeComponent, PageHeaderComponent,
    SkeletonComponent, TimelineComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './claim-detail.component.html',
  styleUrl: './claim-detail.component.scss',
})
export class ClaimDetailComponent {
  private readonly api = inject(ClaimsApiService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  /** Current claim id; the route is reused when only :id changes (e.g. opening a notification). */
  private id = '';

  protected readonly claim = signal<ClaimDetail | null>(null);
  protected readonly actionError = signal<string | null>(null);
  private readonly pollError = signal<string | null>(null);
  protected readonly error = computed(() => this.actionError() ?? this.pollError());
  protected readonly busy = signal(false);
  protected readonly dragOver = signal(false);
  private readonly drafts = signal<Record<string, string>>({});
  private readonly pollExhausted = signal(false);
  private readonly pollFailed = signal(false);

  protected readonly assessing = computed(
    () => this.claim()?.summary.priority === 'Unassessed' && !this.pollExhausted() && !this.pollFailed(),
  );
  // UI convenience only (the server stays authoritative): a closed claim accepts no responses or documents.
  protected readonly isOpen = computed(() => isOpenStatus(this.claim()?.summary.status));
  protected readonly openRequests = computed<InformationRequest[]>(
    () => this.claim()?.informationRequests.filter((r) => r.response === null && r.cancelledAt === null) ?? [],
  );
  /** Answered requests, plus open ones while the claim is open (a closed claim offers no response box). */
  protected readonly visibleRequests = computed<InformationRequest[]>(() => {
    const all = this.claim()?.informationRequests ?? [];
    const open = this.isOpen() ? this.openRequests() : [];
    return [...open, ...all.filter((r) => r.response !== null)];
  });

  private pollSub?: Subscription;

  constructor() {
    this.route.paramMap
      .pipe(
        map((p) => p.get('id') ?? ''),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe((id) => this.load(id));
  }

  /** Shows the claim for `id` from scratch: clears the previous claim's state and restarts polling. */
  private load(id: string): void {
    this.id = id;
    this.claim.set(null);
    this.actionError.set(null);
    this.pollError.set(null);
    this.busy.set(false);
    this.drafts.set({});
    this.startPolling();
  }

  /** Ignores late responses for a claim we have navigated away from. */
  private accept(c: ClaimDetail): void {
    if (c.summary.id === this.id) this.claim.set(c);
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
      next: (c) => this.accept(c),
      error: (e) => this.actionError.set(problemMessage(e)),
    });
  }

  private fail(e: unknown): void {
    this.busy.set(false);
    this.actionError.set(problemMessage(e));
    // a conflict means our view is stale: show the current state
    if ((e as { status?: number }).status === 409) this.refetch();
  }

  protected draft(requestId: string): string {
    return this.drafts()[requestId] ?? '';
  }

  protected setDraft(requestId: string, event: Event): void {
    const value = (event.target as HTMLTextAreaElement).value;
    this.drafts.update((d) => ({ ...d, [requestId]: value }));
  }

  protected respond(r: InformationRequest, text: string): void {
    if (!text.trim()) return;
    this.busy.set(true);
    this.actionError.set(null);
    this.api.respond(this.id, r.id, text.trim()).subscribe({
      next: (c) => {
        this.accept(c);
        this.busy.set(false);
        this.drafts.update(({ [r.id]: _, ...rest }) => rest);
        this.toast.success('Response sent');
      },
      error: (e) => this.fail(e),
    });
  }

  protected upload(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.uploadFile(file, () => (input.value = ''));
  }

  protected onDragOver(event: DragEvent): void {
    event.preventDefault();
    if (!this.busy()) this.dragOver.set(true);
  }

  protected onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragOver.set(false);
    const file = event.dataTransfer?.files?.[0];
    if (file && !this.busy()) this.uploadFile(file, () => undefined);
  }

  private uploadFile(file: File, reset: () => void): void {
    const problem = this.checkFile(file);
    if (problem) {
      this.actionError.set(problem);
      reset();
      return;
    }
    this.busy.set(true);
    this.actionError.set(null);
    this.api.upload(this.id, file).subscribe({
      next: () => {
        reset();
        this.busy.set(false);
        this.toast.success('Document uploaded');
        this.refetch();
      },
      error: (e) => {
        reset();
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

  protected typeIcon(type: string): string {
    return CLAIM_TYPE_ICONS[type] ?? 'description';
  }

  protected fileIcon(d: DocumentDto): string {
    return fileIcon(d);
  }

  protected officerInitials(name: string): string {
    return initials(name);
  }
}

function isTransient(e: unknown): boolean {
  const status = (e as { status?: number }).status;
  return status === undefined || status === 0 || status >= 500;
}
