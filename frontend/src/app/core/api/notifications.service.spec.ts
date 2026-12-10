import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { NotificationsService } from './notifications.service';
import { AuthService } from '../auth/auth.service';
import { AuthUser } from './api-types';

describe('NotificationsService', () => {
  const user = signal<AuthUser | null>(null);
  let http: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    user.set(null);
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: AuthService, useValue: { user } }],
    });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => vi.useRealTimers());

  const url = '/api/notifications?unreadOnly=true';
  const n = { id: 'n1', claimId: 'c', message: 'm', createdAt: '2026-01-01T00:00:00Z', read: false };

  it('does not poll while logged out, polls every 15 s once logged in, survives errors, stops on logout', async () => {
    const svc = TestBed.inject(NotificationsService);
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(20000);
    http.expectNone(url);

    user.set({ id: 'u', email: 'e', displayName: 'd', role: 'Claimant' });
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
    http.expectOne(url).flush([n]);
    expect(svc.unread().length).toBe(1);

    await vi.advanceTimersByTimeAsync(15000);
    http.expectOne(url).flush('boom', { status: 500, statusText: 'err' });
    expect(svc.unread().length).toBe(1); // last list kept

    await vi.advanceTimersByTimeAsync(15000);
    http.expectOne(url).flush([]);
    expect(svc.unread().length).toBe(0);

    user.set(null);
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(30000);
    http.expectNone(url);
  });

  it('markRead posts and removes the item locally', async () => {
    user.set({ id: 'u', email: 'e', displayName: 'd', role: 'Claimant' });
    const svc = TestBed.inject(NotificationsService);
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
    http.expectOne(url).flush([n]);
    svc.markRead('n1');
    const post = http.expectOne('/api/notifications/n1/read');
    expect(post.request.method).toBe('POST');
    post.flush(null, { status: 204, statusText: 'No Content' });
    expect(svc.unread().length).toBe(0);
  });
});
