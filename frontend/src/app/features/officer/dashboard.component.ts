import { DecimalPipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { LiabilitySummary, MyWorkload, TeamWorkload } from '../../core/api/api-types';
import { ReportingApiService } from '../../core/api/reporting-api.service';
import { STATUS_LABELS } from '../../shared/status-chip.component';
import { problemMessage } from '../../shared/problem';

@Component({
  selector: 'app-dashboard',
  imports: [GbpPipe, DecimalPipe, RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a mat-button routerLink="..">&larr; Queue</a>
    <h1>Dashboard</h1>
    @if (error()) { <p role="alert" class="error">{{ error() }}</p> }

    <h2>My workload</h2>
    @if (mine(); as m) {
      <div class="cards">
        <mat-card><mat-card-content><div class="n">{{ m.openAssigned }}</div>Open</mat-card-content></mat-card>
        <mat-card><mat-card-content><div class="n">{{ m.underReview }}</div>Under review</mat-card-content></mat-card>
        <mat-card><mat-card-content><div class="n">{{ m.informationRequested }}</div>Info requested</mat-card-content></mat-card>
        <mat-card><mat-card-content><div class="n">{{ m.overSla }}</div>Over SLA</mat-card-content></mat-card>
        <mat-card><mat-card-content><div class="n">{{ m.oldestOpenAgeDays ?? '–' }}</div>Oldest open (days)</mat-card-content></mat-card>
        <mat-card><mat-card-content><div class="n">{{ m.closedLast30Days }}</div>Closed in 30 days</mat-card-content></mat-card>
        <mat-card><mat-card-content><div class="n">{{ m.avgDaysToClose === null ? '–' : (m.avgDaysToClose | number: '1.0-1') }}</div>Avg days to close</mat-card-content></mat-card>
      </div>
    }

    <h2>Team</h2>
    @if (team(); as t) {
      <p>Unassigned: {{ t.unassigned }} (oldest {{ t.oldestUnassignedAgeDays ?? '–' }} days)</p>
      <table aria-label="Team workload">
        <thead><tr><th>Officer</th><th>Open</th><th>Over SLA</th><th>Closed in 30 days</th></tr></thead>
        <tbody>
          @for (o of t.officers; track o.officerId) {
            <tr><td>{{ o.name }}</td><td>{{ o.openAssigned }}</td><td>{{ o.overSla }}</td><td>{{ o.closedLast30Days }}</td></tr>
          }
        </tbody>
      </table>
    }

    <h2>Liability</h2>
    @if (liability(); as l) {
      <p class="total" data-testid="outstanding-reserve">
        Outstanding reserve: {{ l.outstandingReserve | gbp }}
        across {{ l.openClaims }} open claims
        (claimed {{ l.outstandingClaimed | gbp }})
      </p>
      <p>Settled in last 30 days: {{ l.settledLast30Days }} ({{ l.settledAmountLast30Days | gbp }})</p>
      <div class="cards">
        @for (g of groups(l); track g.title) {
          <table [attr.aria-label]="g.title">
            <thead><tr><th>{{ g.title }}</th><th>Open</th><th>Reserve</th></tr></thead>
            <tbody>
              @for (r of g.rows; track r.key) {
                <tr><td>{{ g.title === 'By status' ? statusLabel(r.key) : r.key }}</td><td>{{ r.openClaims }}</td><td>{{ r.outstandingReserve | gbp }}</td></tr>
              }
            </tbody>
          </table>
        }
      </div>
    }
  `,
  styles: `
    .cards { display: flex; flex-wrap: wrap; gap: 16px; align-items: flex-start; }
    .n { font-size: 28px; font-weight: 500; }
    table { border-collapse: collapse; min-width: 260px; }
    th, td { text-align: left; padding: 6px 12px; border-bottom: 1px solid #ddd; }
    .total { font-size: 18px; }
    .error { color: #b71c1c; }
  `,
})
export class DashboardComponent {
  private readonly api = inject(ReportingApiService);
  protected readonly mine = signal<MyWorkload | null>(null);
  protected readonly team = signal<TeamWorkload | null>(null);
  protected readonly liability = signal<LiabilitySummary | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    const fail = (e: unknown) => this.error.set(problemMessage(e, "Couldn't load the dashboard."));
    this.api.myWorkload().subscribe({ next: (v) => this.mine.set(v), error: fail });
    this.api.teamWorkload().subscribe({ next: (v) => this.team.set(v), error: fail });
    this.api.liability().subscribe({ next: (v) => this.liability.set(v), error: fail });
  }

  protected statusLabel(key: string): string {
    return (STATUS_LABELS as Record<string, string>)[key] ?? key;
  }

  protected groups(l: LiabilitySummary) {
    return [
      { title: 'By market', rows: l.byMarket },
      { title: 'By type', rows: l.byType },
      { title: 'By status', rows: l.byStatus },
    ];
  }
}
