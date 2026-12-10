import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { TimelineEntry } from '../core/api/api-types';

@Component({
  selector: 'app-timeline',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ol class="timeline" aria-label="Claim timeline">
      @for (e of entries(); track $index) {
        <li>
          <time [attr.datetime]="e.occurredAt">{{ e.occurredAt | date: 'medium' }}</time>
          <span class="summary">{{ e.summary }}</span>
        </li>
      } @empty {
        <li>No events yet.</li>
      }
    </ol>
  `,
  styles: `
    .timeline { list-style: none; margin: 0; padding: 0 0 0 12px; border-left: 2px solid #ccc; }
    li { margin: 0 0 12px; padding-left: 12px; display: flex; flex-direction: column; }
    time { font-size: 12px; color: #666; }
  `,
})
export class TimelineComponent {
  readonly entries = input.required<TimelineEntry[]>();
}
