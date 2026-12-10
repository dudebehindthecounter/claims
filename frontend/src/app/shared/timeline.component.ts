import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { TimelineEntry } from '../core/api/api-types';
import { RelativeTimePipe } from './format.pipes';

const EVENT_ICONS: Record<string, { icon: string; tone: string }> = {
  ClaimSubmitted: { icon: 'send', tone: 'info' },
  ClaimTriaged: { icon: 'insights', tone: 'info' },
  ClaimAssigned: { icon: 'assignment_ind', tone: 'info' },
  InformationRequested: { icon: 'help_outline', tone: 'violet' },
  InformationProvided: { icon: 'reply', tone: 'violet' },
  ReserveAdjusted: { icon: 'account_balance', tone: 'neutral' },
  DocumentUploaded: { icon: 'attach_file', tone: 'neutral' },
  ClaimSettled: { icon: 'check_circle', tone: 'success' },
  ClaimRejected: { icon: 'cancel', tone: 'danger' },
};

/** Vertical timeline: an icon per event type, relative time with the absolute time on hover. */
@Component({
  selector: 'app-timeline',
  imports: [DatePipe, MatIconModule, RelativeTimePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ol class="timeline" aria-label="Claim timeline">
      @for (e of entries(); track $index) {
        <li>
          <span class="marker" [class]="'marker tone-' + meta(e).tone" aria-hidden="true"><mat-icon>{{ meta(e).icon }}</mat-icon></span>
          <div class="body">
            <span class="summary">{{ e.summary }}</span>
            <time [attr.datetime]="e.occurredAt" [title]="e.occurredAt | date: 'd MMM y, HH:mm'">
              {{ e.occurredAt | relativeTime }}<span class="sr-only"> ({{ e.occurredAt | date: 'd MMM y, HH:mm' }})</span>
            </time>
          </div>
        </li>
      } @empty {
        <li class="empty">No events yet.</li>
      }
    </ol>
  `,
  styles: `
    .timeline { list-style: none; margin: 0; padding: 0; }
    li { position: relative; display: flex; gap: var(--app-space-3); padding-bottom: var(--app-space-4); }
    li:not(:last-child)::before { content: ''; position: absolute; left: 15px; top: 32px; bottom: 0; width: 2px; background: var(--app-color-border); }
    .marker { flex: none; width: 32px; height: 32px; border-radius: 50%; display: grid; place-items: center; border: 1px solid; }
    .marker mat-icon { font-size: 16px; width: 16px; height: 16px; }
    .tone-info { color: var(--app-color-info); background: var(--app-color-info-bg); border-color: var(--app-color-info-border); }
    .tone-violet { color: var(--app-color-violet); background: var(--app-color-violet-bg); border-color: var(--app-color-violet-border); }
    .tone-success { color: var(--app-color-success); background: var(--app-color-success-bg); border-color: var(--app-color-success-border); }
    .tone-danger { color: var(--app-color-danger); background: var(--app-color-danger-bg); border-color: var(--app-color-danger-border); }
    .tone-neutral { color: var(--app-color-neutral); background: var(--app-color-neutral-bg); border-color: var(--app-color-neutral-border); }
    .body { display: flex; flex-direction: column; padding-top: 5px; min-width: 0; }
    .summary { font-weight: 500; overflow-wrap: anywhere; }
    time { font-size: 12px; color: var(--app-color-text-secondary); cursor: default; }
    .empty { color: var(--app-color-text-secondary); }
  `,
})
export class TimelineComponent {
  readonly entries = input.required<TimelineEntry[]>();
  protected meta(e: TimelineEntry) {
    return EVENT_ICONS[e.eventType] ?? { icon: 'radio_button_checked', tone: 'neutral' };
  }
}
