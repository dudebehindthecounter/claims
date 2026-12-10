import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { NotificationsBellComponent } from './notifications-bell.component';
import { NotificationsService } from '../core/api/notifications.service';
import { AppNotification } from '../core/api/api-types';

describe('NotificationsBellComponent', () => {
  it('bell shows unread count from service', () => {
    const unread = signal<AppNotification[]>([
      { id: 'n1', claimId: 'c1', message: 'm1', createdAt: '2026-01-01T00:00:00Z', read: false },
      { id: 'n2', claimId: 'c2', message: 'm2', createdAt: '2026-01-01T00:00:00Z', read: false },
    ]);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: NotificationsService, useValue: { unread, markRead: () => {} } }],
    });
    const fixture = TestBed.createComponent(NotificationsBellComponent);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[data-testid="unread-count"]').textContent.trim()).toBe('2');
  });
});
