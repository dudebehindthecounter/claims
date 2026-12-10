import { DatePipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatTableModule } from '@angular/material/table';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimSummary } from '../../core/api/api-types';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';

@Component({
  selector: 'app-claims-list',
  imports: [RouterLink, MatButtonModule, MatTableModule, StatusChipComponent, GbpPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <h1>My claims</h1>
      <a mat-flat-button routerLink="new">New claim</a>
    </div>
    @if (error()) {
      <p role="alert" class="error">{{ error() }}</p>
    }
    @if (claims(); as rows) {
      @if (rows.length === 0) {
        <p>You have no claims yet.</p>
      } @else {
        <table mat-table [dataSource]="rows">
          <ng-container matColumnDef="reference">
            <th mat-header-cell *matHeaderCellDef>Reference</th>
            <td mat-cell *matCellDef="let c"><a [routerLink]="[c.id]">{{ c.reference }}</a></td>
          </ng-container>
          <ng-container matColumnDef="type">
            <th mat-header-cell *matHeaderCellDef>Type</th>
            <td mat-cell *matCellDef="let c">{{ c.type }}</td>
          </ng-container>
          <ng-container matColumnDef="status">
            <th mat-header-cell *matHeaderCellDef>Status</th>
            <td mat-cell *matCellDef="let c"><app-status-chip [status]="c.status" /></td>
          </ng-container>
          <ng-container matColumnDef="priority">
            <th mat-header-cell *matHeaderCellDef>Priority</th>
            <td mat-cell *matCellDef="let c">{{ c.priority === 'Unassessed' ? 'Assessing…' : c.priority }}</td>
          </ng-container>
          <ng-container matColumnDef="claimedAmount">
            <th mat-header-cell *matHeaderCellDef>Claimed</th>
            <td mat-cell *matCellDef="let c">{{ c.claimedAmount | gbp }}</td>
          </ng-container>
          <ng-container matColumnDef="submittedAt">
            <th mat-header-cell *matHeaderCellDef>Submitted</th>
            <td mat-cell *matCellDef="let c">{{ c.submittedAt | date: 'mediumDate' }}</td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns"></tr>
        </table>
      }
    }
  `,
  styles: `
    .head { display: flex; justify-content: space-between; align-items: center; }
    table { width: 100%; }
    .error { color: #b71c1c; }
  `,
})
export class ClaimsListComponent {
  private readonly api = inject(ClaimsApiService);
  protected readonly columns = ['reference', 'type', 'status', 'priority', 'claimedAmount', 'submittedAt'];
  protected readonly claims = signal<ClaimSummary[] | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.api.mine().subscribe({
      next: (c) => this.claims.set(c),
      error: (e) => this.error.set(problemMessage(e)),
    });
  }
}
