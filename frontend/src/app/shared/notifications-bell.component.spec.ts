import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { NotificationsBellComponent } from './notifications-bell.component';
import { NotificationsService } from '../core/api/notifications.service';
import { AppNotification } from '../core/api/api-types';

describe('NotificationsBellComponent', () => {
  function render(items: AppNotification[]) {
    const unread = signal<AppNotification[]>(items);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: NotificationsService, useValue: { unread, markRead: () => {} } }],
    });
    const fixture = TestBed.createComponent(NotificationsBellComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('bell shows unread count from service', () => {
    const el = render([
      { id: 'n1', claimId: 'c1', message: 'm1', createdAt: '2026-01-01T00:00:00Z', read: false },
      { id: 'n2', claimId: 'c2', message: 'm2', createdAt: '2026-01-01T00:00:00Z', read: false },
    ]);
    expect(el.querySelector('[data-testid="unread-count"]')?.textContent?.trim()).toBe('2');
    expect(el.querySelector('button')?.getAttribute('aria-label')).toBe('Notifications, 2 unread');
  });

  it('shows no badge when there is nothing unread, but keeps the accessible label', () => {
    const el = render([]);
    expect(el.querySelector('[data-testid="unread-count"]')).toBeNull();
    expect(el.querySelector('button')?.getAttribute('aria-label')).toBe('Notifications, 0 unread');
  });
});
