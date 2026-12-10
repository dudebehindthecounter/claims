import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { ClaimStatus } from '../core/api/api-types';

export const STATUS_LABELS: Record<ClaimStatus, string> = {
  Submitted: 'Submitted',
  UnderReview: 'Under review',
  InformationRequested: 'Information requested',
  Settled: 'Settled',
  Rejected: 'Rejected',
};

/** Semantic tone per status; the text label is always shown, so colour is never the only cue. */
export const STATUS_TONES: Record<ClaimStatus, 'info' | 'warning' | 'violet' | 'success' | 'danger'> = {
  Submitted: 'info',
  UnderReview: 'warning',
  InformationRequested: 'violet',
  Settled: 'success',
  Rejected: 'danger',
};

@Component({
  selector: 'app-status-chip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="chip" [class]="'chip tone-' + tone()" [attr.data-status]="status()"><span class="dot" aria-hidden="true"></span>{{ label() }}</span>`,
  styles: `
    .chip { display: inline-flex; align-items: center; gap: 6px; padding: 2px 10px; border-radius: var(--app-radius-pill);
      font-size: 12px; font-weight: 600; line-height: 20px; white-space: nowrap; border: 1px solid; }
    .dot { width: 6px; height: 6px; border-radius: 50%; background: currentColor; }
    .tone-info { color: var(--app-color-info); background: var(--app-color-info-bg); border-color: var(--app-color-info-border); }
    .tone-warning { color: var(--app-color-warning); background: var(--app-color-warning-bg); border-color: var(--app-color-warning-border); }
    .tone-violet { color: var(--app-color-violet); background: var(--app-color-violet-bg); border-color: var(--app-color-violet-border); }
    .tone-success { color: var(--app-color-success); background: var(--app-color-success-bg); border-color: var(--app-color-success-border); }
    .tone-danger { color: var(--app-color-danger); background: var(--app-color-danger-bg); border-color: var(--app-color-danger-border); }
  `,
})
export class StatusChipComponent {
  readonly status = input.required<ClaimStatus>();
  protected readonly label = computed(() => STATUS_LABELS[this.status()] ?? this.status());
  protected readonly tone = computed(() => STATUS_TONES[this.status()] ?? 'info');
}
