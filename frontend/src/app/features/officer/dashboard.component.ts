import { DecimalPipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { LiabilitySummary, MyWorkload, TeamWorkload } from '../../core/api/api-types';
import { ReportingApiService } from '../../core/api/reporting-api.service';
import { AuthService } from '../../core/auth/auth.service';
import { STATUS_LABELS } from '../../shared/status-chip.component';
import { problemMessage } from '../../shared/problem';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { SkeletonComponent } from '../../shared/skeleton.component';
import { AgePipe } from '../../shared/format.pipes';
import { initials } from '../../shared/format';

@Component({
  selector: 'app-dashboard',
  imports: [GbpPipe, DecimalPipe, AgePipe, RouterLink, MatButtonModule, MatIconModule, PageHeaderComponent, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
})
export class DashboardComponent {
  private readonly api = inject(ReportingApiService);
  private readonly auth = inject(AuthService);
  protected readonly meId = computed(() => this.auth.user()?.id ?? null);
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

  protected initialsOf(name: string): string {
    return initials(name);
  }

  /** Share of the total as a percentage, for the inline CSS bar. */
  protected share(value: number, total: number): number {
    return total > 0 ? Math.max(0, Math.min(100, (value / total) * 100)) : 0;
  }

  protected groups(l: LiabilitySummary) {
    return [
      { title: 'By market', column: 'Market', rows: l.byMarket },
      { title: 'By type', column: 'Type', rows: l.byType },
      { title: 'By status', column: 'Status', rows: l.byStatus },
    ];
  }
}
