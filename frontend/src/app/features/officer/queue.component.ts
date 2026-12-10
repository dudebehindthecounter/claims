import { DatePipe } from '@angular/common';
import { GbpPipe } from '../../shared/gbp.pipe';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { ClaimSummary } from '../../core/api/api-types';
import { OfficerApiService, QueueFilter } from '../../core/api/officer-api.service';
import { problemMessage } from '../../shared/problem';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { MARKETS } from '../../shared/constants';

type Tab = 'unassigned' | 'me';

@Component({
  selector: 'app-queue',
  imports: [
    GbpPipe, DatePipe, RouterLink, MatButtonModule, MatButtonToggleModule, MatFormFieldModule, MatSelectModule,
    StatusChipComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="bar">
      <h1>Claims queue</h1>
      <a mat-button routerLink="dashboard">Dashboard</a>
    </div>
    <mat-button-toggle-group [value]="tab()" (change)="setTab($event.value)" aria-label="Queue">
      <mat-button-toggle value="unassigned">Unassigned</mat-button-toggle>
      <mat-button-toggle value="me">Mine</mat-button-toggle>
    </mat-button-toggle-group>
    <div class="filters">
      <mat-form-field>
        <mat-label>Market</mat-label>
        <mat-select [value]="market()" (selectionChange)="setFilter('market', $event.value)">
          <mat-option value="">Any</mat-option>
          @for (m of markets; track m) { <mat-option [value]="m">{{ m }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Type</mat-label>
        <mat-select [value]="type()" (selectionChange)="setFilter('type', $event.value)">
          <mat-option value="">Any</mat-option>
          <mat-option value="Motor">Motor</mat-option>
          <mat-option value="Property">Property</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Priority</mat-label>
        <mat-select [value]="priority()" (selectionChange)="setFilter('priority', $event.value)">
          <mat-option value="">Any</mat-option>
          <mat-option value="High">High</mat-option>
          <mat-option value="Normal">Normal</mat-option>
          <mat-option value="Unassessed">Unassessed</mat-option>
        </mat-select>
      </mat-form-field>
    </div>
    @if (error()) { <p role="alert" class="error">{{ error() }}</p> }
    <table>
      <thead>
        <tr><th>Reference</th><th>Type</th><th>Market</th><th>Status</th><th>Priority</th><th>Claimed</th><th>Submitted</th><th>Age</th><th></th></tr>
      </thead>
      <tbody>
        @for (c of items(); track c.id) {
          <tr>
            <td><a [routerLink]="['claims', c.id]">{{ c.reference }}</a></td>
            <td>{{ c.type }}</td>
            <td>{{ c.market }}</td>
            <td><app-status-chip [status]="c.status" /></td>
            <td>{{ c.priority }}</td>
            <td>{{ c.claimedAmount | gbp }}</td>
            <td>{{ c.submittedAt | date: 'mediumDate' }}</td>
            <td>{{ c.ageDays }}d</td>
            <td>
              @if (tab() === 'unassigned') {
                <button mat-stroked-button type="button" [disabled]="busyId() === c.id" (click)="pickup(c)">Pick up</button>
              }
            </td>
          </tr>
        } @empty {
          <tr><td colspan="9">{{ loading() ? 'Loading…' : 'No claims.' }}</td></tr>
        }
      </tbody>
    </table>
    <div class="pager">
      <button mat-button type="button" [disabled]="page() <= 1" (click)="go(page() - 1)">Previous</button>
      <span>Page {{ page() }} of {{ pages() }} ({{ total() }} claims)</span>
      <button mat-button type="button" [disabled]="page() >= pages()" (click)="go(page() + 1)">Next</button>
    </div>
  `,
  styles: `
    .bar { display: flex; align-items: center; gap: 16px; }
    .filters { display: flex; gap: 12px; margin-top: 16px; }
    table { width: 100%; border-collapse: collapse; }
    th, td { text-align: left; padding: 6px 8px; border-bottom: 1px solid #ddd; }
    .error { color: #b71c1c; }
  `,
})
export class QueueComponent {
  private readonly api = inject(OfficerApiService);
  protected readonly markets = MARKETS;

  protected readonly tab = signal<Tab>('unassigned');
  protected readonly market = signal('');
  protected readonly type = signal('');
  protected readonly priority = signal('');
  protected readonly page = signal(1);
  protected readonly pages = signal(1);
  protected readonly total = signal(0);
  protected readonly items = signal<ClaimSummary[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly busyId = signal<string | null>(null);

  constructor() {
    this.load();
  }

  protected setTab(tab: Tab): void {
    this.tab.set(tab);
    this.go(1);
  }

  protected setFilter(key: 'market' | 'type' | 'priority', value: string): void {
    this[key].set(value);
    this.go(1);
  }

  protected go(page: number): void {
    this.page.set(page);
    this.load();
  }

  private load(): void {
    const filter: QueueFilter = {
      assigned: this.tab(),
      // "Mine" is the officer's working list, so closed claims are left out
      open: this.tab() === 'me' ? true : undefined,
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
        this.pages.set(Math.max(1, Math.ceil(p.total / (p.pageSize || 1))));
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
