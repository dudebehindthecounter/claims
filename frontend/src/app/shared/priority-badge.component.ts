import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { ClaimPriority } from '../core/api/api-types';

/**
 * Priority as a badge: High = danger tint with an icon, Normal = neutral, Unassessed = muted pending copy.
 * A visually hidden "Priority:" prefix keeps the meaning for screen readers outside a labelled column.
 */
@Component({
  selector: 'app-priority-badge',
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="badge" [class.high]="priority() === 'High'" [class.pending]="priority() === 'Unassessed'">
      @if (priority() === 'High') { <mat-icon aria-hidden="true">priority_high</mat-icon> }
      @if (priority() === 'Unassessed') { <mat-icon aria-hidden="true">hourglass_empty</mat-icon> }
      <span class="sr-only">Priority: </span>{{ label() }}
    </span>
  `,
  styles: `
    .badge { display: inline-flex; align-items: center; gap: 2px; padding: 2px 10px; border-radius: var(--app-radius-pill);
      font-size: 12px; font-weight: 600; line-height: 20px; white-space: nowrap;
      color: var(--app-color-neutral); background: var(--app-color-neutral-bg); border: 1px solid var(--app-color-neutral-border); }
    .high { color: var(--app-color-danger); background: var(--app-color-danger-bg); border-color: var(--app-color-danger-border); }
    .pending { color: var(--app-color-text-secondary); background: transparent; border-style: dashed; font-weight: 500; }
    mat-icon { font-size: 14px; width: 14px; height: 14px; margin-left: -4px; }
  `,
})
export class PriorityBadgeComponent {
  readonly priority = input.required<ClaimPriority>();
  /** Copy for Unassessed; detail pages override it when triage has stalled. */
  readonly pendingLabel = input('Assessing…');
  protected readonly label = computed(() => (this.priority() === 'Unassessed' ? this.pendingLabel() : this.priority()));
}
