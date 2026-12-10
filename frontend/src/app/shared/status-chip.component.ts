import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatChipsModule } from '@angular/material/chips';
import { ClaimStatus } from '../core/api/api-types';

export const STATUS_LABELS: Record<ClaimStatus, string> = {
  Submitted: 'Submitted',
  UnderReview: 'Under review',
  InformationRequested: 'Information requested',
  Settled: 'Settled',
  Rejected: 'Rejected',
};

@Component({
  selector: 'app-status-chip',
  imports: [MatChipsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<mat-chip [class]="'status-' + status()" [disableRipple]="true">{{ label() }}</mat-chip>`,
  styles: `
    .status-Settled { --mat-chip-label-text-color: #1b5e20; }
    .status-Rejected { --mat-chip-label-text-color: #b71c1c; }
    .status-InformationRequested { --mat-chip-label-text-color: #e65100; }
  `,
})
export class StatusChipComponent {
  readonly status = input.required<ClaimStatus>();
  protected readonly label = computed(() => STATUS_LABELS[this.status()] ?? this.status());
}
