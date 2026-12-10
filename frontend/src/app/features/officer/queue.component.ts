import { DatePipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { ClaimSummary } from '../../core/api/api-types';
import { OfficerApiService, QueueFilter } from '../../core/api/officer-api.service';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { PriorityBadgeComponent } from '../../shared/priority-badge.component';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { EmptyStateComponent } from '../../shared/empty-state.component';
import { SkeletonComponent } from '../../shared/skeleton.component';
import { ToastService } from '../../shared/toast.service';
import { AgePipe } from '../../shared/format.pipes';
import { CLAIM_TYPE_ICONS, isOverSla } from '../../shared/format';
import { MARKETS } from '../../shared/constants';

type Tab = 'unassigned' | 'me';

@Component({
  selector: 'app-queue',
  imports: [
    GbpPipe, DatePipe, AgePipe, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatProgressBarModule,
    MatSelectModule, StatusChipComponent, PriorityBadgeComponent, PageHeaderComponent, EmptyStateComponent, SkeletonComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './queue.component.html',
  styleUrl: './queue.component.scss',
})
export class QueueComponent {
  private readonly api = inject(OfficerApiService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  protected readonly markets = MARKETS;
  protected readonly tabs: { value: Tab; label: string }[] = [
    { value: 'unassigned', label: 'Unassigned' },
    { value: 'me', label: 'Mine' },
  ];

  protected readonly tab = signal<Tab>('unassigned');
  protected readonly market = signal('');
  protected readonly type = signal('');
  protected readonly priority = signal('');
  protected readonly page = signal(1);
  protected readonly pages = signal(1);
  protected readonly total = signal(0);
  private readonly pageSize = signal(20);
  protected readonly items = signal<ClaimSummary[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly busyId = signal<string | null>(null);
  /** Last known total per tab under the current filters (from the paged result's Total). */
  protected readonly counts = signal<Partial<Record<Tab, number>>>({});

  protected readonly hasFilters = computed(() => !!(this.market() || this.type() || this.priority()));
  protected readonly rangeLabel = computed(() => {
    const total = this.total();
    if (!total) return '0 claims';
    const from = (this.page() - 1) * this.pageSize() + 1;
    const to = Math.min(total, from + this.items().length - 1);
    return `${from}–${to} of ${total} claims`;
  });

  constructor() {
    this.load();
  }

  protected setTab(tab: Tab): void {
    this.tab.set(tab);
    this.items.set([]);
    this.go(1);
  }

  protected onTabKey(event: KeyboardEvent): void {
    if (event.key !== 'ArrowRight' && event.key !== 'ArrowLeft') return;
    event.preventDefault();
    const next: Tab = this.tab() === 'unassigned' ? 'me' : 'unassigned';
    this.setTab(next);
    document.getElementById('tab-' + next)?.focus();
  }

  protected setFilter(key: 'market' | 'type' | 'priority', value: string): void {
    this[key].set(value);
    this.counts.set({});
    this.go(1);
  }

  protected clearFilters(): void {
    this.market.set('');
    this.type.set('');
    this.priority.set('');
    this.counts.set({});
    this.go(1);
  }

  protected go(page: number): void {
    this.page.set(page);
    this.load();
  }

  protected open(c: ClaimSummary): void {
    void this.router.navigate(['/officer/claims', c.id]);
  }

  protected typeIcon(type: string): string {
    return CLAIM_TYPE_ICONS[type] ?? 'description';
  }

  protected overSla(c: ClaimSummary): boolean {
    return isOverSla(c);
  }

  private load(): void {
    const tab = this.tab();
    const filter: QueueFilter = {
      assigned: tab,
      // "Mine" is the officer's working list, so closed claims are left out
      open: tab === 'me' ? true : undefined,
      market: this.market(),
      type: this.type(),
      priority: this.priority(),
      page: this.page(),
    };
    this.loading.set(true);
    this.api.queue(filter).subscribe({
      next: (p) => {
        this.items.set(p.items);
        this.total.set(p.total);
        this.pageSize.set(p.pageSize || 20);
        this.pages.set(Math.max(1, Math.ceil(p.total / (p.pageSize || 1))));
        this.counts.update((c) => ({ ...c, [tab]: p.total }));
        this.loading.set(false);
        this.error.set(null);
      },
      error: (e) => {
        this.loading.set(false);
        this.error.set(problemMessage(e, "Couldn't load the queue."));
      },
    });
  }

  protected pickup(c: ClaimSummary): void {
    this.busyId.set(c.id);
    this.error.set(null);
    this.api.pickup(c.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.toast.success(`Claim picked up: ${c.reference}`);
        this.counts.update(({ me: _, ...rest }) => rest);
        this.load();
      },
      error: (e) => {
        this.busyId.set(null);
        this.error.set(problemMessage(e)); // e.g. 409: someone else picked it up
        this.load();
      },
    });
  }
}
