import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { MatBadgeModule } from '@angular/material/badge';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { AuthService } from '../core/auth/auth.service';
import { AppNotification } from '../core/api/api-types';
import { NotificationsService } from '../core/api/notifications.service';

@Component({
  selector: 'app-notifications-bell',
  imports: [DatePipe, MatBadgeModule, MatButtonModule, MatIconModule, MatMenuModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button mat-icon-button type="button" [matMenuTriggerFor]="menu" [attr.aria-label]="'Notifications: ' + svc.unread().length + ' unread'">
      <mat-icon>notifications</mat-icon>
      <span class="count" data-testid="unread-count">{{ svc.unread().length }}</span>
    </button>
    <mat-menu #menu="matMenu">
      @for (n of svc.unread(); track n.id) {
        <button mat-menu-item type="button" (click)="open(n)">
          <span class="msg">{{ n.message }}<small> {{ n.createdAt | date: 'short' }}</small></span>
        </button>
      } @empty {
        <span class="empty">No new notifications</span>
      }
    </mat-menu>
  `,
  styles: `
    .count { font-size: 12px; font-weight: 600; margin-left: 2px; }
    .empty { display: block; padding: 8px 16px; }
    .msg { white-space: normal; }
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
}
