import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { AuthService } from '../core/auth/auth.service';
import { AppNotification } from '../core/api/api-types';
import { NotificationsService } from '../core/api/notifications.service';
import { RelativeTimePipe } from './format.pipes';

@Component({
  selector: 'app-notifications-bell',
  imports: [RelativeTimePipe, MatButtonModule, MatIconModule, MatMenuModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button mat-icon-button type="button" [matMenuTriggerFor]="menu" [attr.aria-label]="'Notifications, ' + svc.unread().length + ' unread'">
      <mat-icon>notifications_none</mat-icon>
      @if (svc.unread().length > 0) {
        <span class="count" data-testid="unread-count" aria-hidden="true">{{ svc.unread().length }}</span>
      }
    </button>
    <mat-menu #menu="matMenu" xPosition="before" class="app-menu">
      <div class="head" (click)="$event.stopPropagation()">
        <strong>Notifications</strong>
        @if (svc.unread().length) { <span class="pill">{{ svc.unread().length }} new</span> }
      </div>
      @for (n of svc.unread(); track n.id) {
        <div class="item">
          <button mat-menu-item type="button" class="open" (click)="open(n)">
            <span class="msg">{{ n.message }}</span>
            <span class="time">{{ n.createdAt | relativeTime }}</span>
          </button>
          <button mat-menu-item type="button" class="mark" (click)="markRead($event, n)" [attr.aria-label]="'Mark read: ' + n.message">
            <mat-icon>done</mat-icon><span class="sr-only">Mark read</span>
          </button>
        </div>
      } @empty {
        <div class="empty" (click)="$event.stopPropagation()">
          <mat-icon aria-hidden="true">notifications_off</mat-icon>
          <span>You're all caught up</span>
        </div>
      }
    </mat-menu>
  `,
  styles: `
    :host { display: inline-block; }
    button { position: relative; }
    .count { position: absolute; top: 4px; right: 4px; min-width: 18px; height: 18px; padding: 0 5px; border-radius: 9px; background: var(--app-color-danger); color: var(--app-color-on-primary); font-size: 11px; font-weight: 700; line-height: 18px; text-align: center; box-shadow: 0 0 0 2px var(--app-color-surface); font-variant-numeric: tabular-nums; }
    .head { display: flex; align-items: center; justify-content: space-between; padding: 8px 16px 10px; border-bottom: 1px solid var(--app-color-border); }
    .pill { font-size: 12px; font-weight: 600; color: var(--app-color-primary); background: var(--app-color-primary-soft); padding: 0 8px; border-radius: 999px; }
    .item { display: flex; align-items: stretch; border-bottom: 1px solid var(--app-color-border); }
    .item:last-child { border-bottom: 0; }
    .open { flex: 1; min-width: 0; height: auto; padding-top: 10px; padding-bottom: 10px; }
    .open ::ng-deep .mat-mdc-menu-item-text { display: flex; flex-direction: column; gap: 2px; }
    .msg { white-space: normal; line-height: 1.35; }
    .time { font-size: 12px; color: var(--app-color-text-secondary); }
    .mark { flex: none; width: 48px; min-width: 48px; padding: 0; justify-content: center; }
    .mark mat-icon { margin: 0; color: var(--app-color-success); }
    .empty { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 24px 16px; color: var(--app-color-text-secondary); }
  `,
})
export class NotificationsBellComponent {
  protected readonly svc = inject(NotificationsService);
  private readonly auth = inject(AuthService, { optional: true });
  private readonly router = inject(Router);

  protected open(n: AppNotification): void {
    this.svc.markRead(n.id);
    const url = this.auth?.user()?.role === 'ClaimsOfficer' ? `/officer/claims/${n.claimId}` : `/claimant/${n.claimId}`;
    void this.router.navigateByUrl(url);
  }

  /** Marks one item read without closing the menu or navigating. */
  protected markRead(event: Event, n: AppNotification): void {
    event.stopPropagation();
    this.svc.markRead(n.id);
  }
}
