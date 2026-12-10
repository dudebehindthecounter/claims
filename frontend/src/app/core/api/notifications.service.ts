import { HttpClient } from '@angular/common/http';
import { Injectable, Signal, effect, inject, signal, untracked } from '@angular/core';
import { EMPTY, Subscription, catchError, exhaustMap, timer } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { AppNotification } from './api-types';

export const NOTIFICATION_POLL_MS = 15_000;

@Injectable({ providedIn: 'root' })
export class NotificationsService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly list = signal<AppNotification[]>([]);
  private pollSub?: Subscription;

  readonly unread: Signal<AppNotification[]> = this.list.asReadonly();

  constructor() {
    // Poll only while a user is logged in; restart when the user changes, stop on logout.
    effect(() => {
      const userId = this.auth.user()?.id ?? null;
      untracked(() => {
        this.pollSub?.unsubscribe();
        this.pollSub = undefined;
        this.list.set([]);
        if (userId) this.start();
      });
    });
  }

  markRead(id: string): void {
    this.http.post(`/api/notifications/${id}/read`, {}).subscribe({
      next: () => this.list.update((l) => l.filter((n) => n.id !== id)),
      error: () => {
        /* keep it listed; the next poll reconciles */
      },
    });
  }

  private start(): void {
    this.pollSub = timer(0, NOTIFICATION_POLL_MS)
      .pipe(
        // a failed poll is swallowed (last list kept); the stream itself never errors
        exhaustMap(() =>
          this.http
            .get<AppNotification[]>('/api/notifications', { params: { unreadOnly: true } })
            .pipe(catchError(() => EMPTY)),
        ),
      )
      .subscribe((items) => this.list.set(items));
  }
}
