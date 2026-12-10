import { DatePipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { ClaimsApiService } from '../../core/api/claims-api.service';
import { ClaimSummary } from '../../core/api/api-types';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { PriorityBadgeComponent } from '../../shared/priority-badge.component';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { EmptyStateComponent } from '../../shared/empty-state.component';
import { SkeletonComponent } from '../../shared/skeleton.component';
import { AgePipe } from '../../shared/format.pipes';
import { CLAIM_TYPE_ICONS } from '../../shared/format';

@Component({
  selector: 'app-claims-list',
  imports: [
    RouterLink, MatButtonModule, MatIconModule, StatusChipComponent, PriorityBadgeComponent, PageHeaderComponent,
    EmptyStateComponent, SkeletonComponent, GbpPipe, DatePipe, AgePipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <app-page-header title="My claims" subtitle="Track the progress of your claims and respond to your claims officer.">
        <a actions mat-flat-button routerLink="new"><mat-icon>add</mat-icon>New claim</a>
      </app-page-header>

      @if (error()) {
        <p role="alert" class="alert"><mat-icon aria-hidden="true">error_outline</mat-icon>{{ error() }}</p>
      }

      <div class="card">
        @if (claims(); as rows) {
          @if (rows.length === 0) {
            <app-empty-state icon="description" title="No claims yet" message="When something happens, tell us about it here. It only takes a few minutes.">
              <a mat-flat-button routerLink="new"><mat-icon>add</mat-icon>Make a claim</a>
            </app-empty-state>
          } @else {
            <div class="table-wrap">
              <table class="data-table">
                <caption class="sr-only">Your claims</caption>
                <thead>
                  <tr><th scope="col">Reference</th><th scope="col">Type</th><th scope="col">Status</th><th scope="col">Priority</th>
                    <th scope="col" class="num">Claimed</th><th scope="col">Submitted</th></tr>
                </thead>
                <tbody>
                  @for (c of rows; track c.id) {
                    <tr class="clickable" (click)="open(c)">
                      <td><a class="ref" [routerLink]="[c.id]" (click)="$event.stopPropagation()">{{ c.reference }}</a></td>
                      <td><span class="type-cell"><mat-icon aria-hidden="true">{{ typeIcon(c.type) }}</mat-icon>{{ c.type }}</span></td>
                      <td><app-status-chip [status]="c.status" /></td>
                      <td><app-priority-badge [priority]="c.priority" /></td>
                      <td class="num">{{ c.claimedAmount | gbp }}</td>
                      <td>{{ c.submittedAt | date: 'd MMM y' }}<span class="sub">{{ c.ageDays | age }}</span></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        } @else if (!error()) {
          <app-skeleton variant="table" [rows]="4" label="Loading your claims" />
        }
      </div>
    </div>
  `,
})
export class ClaimsListComponent {
  private readonly api = inject(ClaimsApiService);
  private readonly router = inject(Router);
  protected readonly claims = signal<ClaimSummary[] | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.api.mine().subscribe({
      next: (c) => this.claims.set(c),
      error: (e) => this.error.set(problemMessage(e)),
    });
  }

  protected typeIcon(type: string): string {
    return CLAIM_TYPE_ICONS[type] ?? 'description';
  }

  /** Whole-row click for pointer users; keyboard users reach the reference link in the first cell. */
  protected open(c: ClaimSummary): void {
    void this.router.navigate(['/claimant', c.id]);
  }
}
