import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { Observable, map } from 'rxjs';

export interface ConfirmData {
  title: string;
  /** The consequence, e.g. "This closes the claim." */
  message: string;
  details?: { label: string; value: string }[];
  confirmLabel: string;
  tone?: 'primary' | 'danger';
}

@Component({
  selector: 'app-confirm-dialog',
  imports: [MatDialogModule, MatButtonModule, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content>
      @if (data.details?.length) {
        <dl class="details">
          @for (d of data.details; track d.label) {
            <div><dt>{{ d.label }}</dt><dd>{{ d.value }}</dd></div>
          }
        </dl>
      }
      <p class="consequence" [class.danger]="data.tone === 'danger'">
        <mat-icon aria-hidden="true">{{ data.tone === 'danger' ? 'warning' : 'info' }}</mat-icon>
        <span>{{ data.message }}</span>
      </p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" [mat-dialog-close]="false">Cancel</button>
      <button mat-flat-button type="button" data-testid="confirm" [class.danger]="data.tone === 'danger'" [mat-dialog-close]="true">
        {{ data.confirmLabel }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .details { margin: 0 0 var(--app-space-4); display: flex; flex-direction: column; gap: var(--app-space-2); }
    .details div { display: flex; justify-content: space-between; gap: var(--app-space-4); }
    .details dt { color: var(--app-color-text-secondary); }
    .details dd { margin: 0; font-weight: 600; text-align: right; overflow-wrap: anywhere; font-variant-numeric: tabular-nums; }
    .consequence { display: flex; gap: var(--app-space-2); align-items: flex-start; margin: 0; padding: var(--app-space-3);
      border-radius: var(--app-radius-control); background: var(--app-color-info-bg); color: var(--app-color-primary-strong); }
    .consequence.danger { background: var(--app-color-warning-bg); color: var(--app-color-warning); }
    button.danger { --mat-button-filled-container-color: var(--app-color-danger); }
  `,
})
export class ConfirmDialogComponent {
  protected readonly data = inject<ConfirmData>(MAT_DIALOG_DATA);
}

/** Opens the confirm dialog; emits true only when the user confirms. */
export function confirmAction(dialog: MatDialog, data: ConfirmData): Observable<boolean> {
  return dialog
    .open<ConfirmDialogComponent, ConfirmData, boolean>(ConfirmDialogComponent, { data, width: '440px', maxWidth: 'calc(100vw - 32px)', autoFocus: 'first-tabbable' })
    .afterClosed()
    .pipe(map((r) => r === true));
}
