import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal, Signal } from '@angular/core';
import { Observable, tap, map } from 'rxjs';
import { AuthUser, LoginResponse } from '../api/api-types';

const STORAGE_KEY = 'claims.auth';

interface StoredAuth {
  token: string;
  user: AuthUser;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly state = signal<StoredAuth | null>(this.restore());

  readonly user: Signal<AuthUser | null> = computed(() => this.state()?.user ?? null);

  token(): string | null {
    return this.state()?.token ?? null;
  }

  login(email: string): Observable<AuthUser> {
    return this.http.post<LoginResponse>('/api/auth/login', { email }).pipe(
      tap((res) => {
        const next: StoredAuth = { token: res.token, user: res.user };
        sessionStorage.setItem(STORAGE_KEY, JSON.stringify(next));
        this.state.set(next);
      }),
      map((res) => res.user),
    );
  }

  logout(): void {
    sessionStorage.removeItem(STORAGE_KEY);
    this.state.set(null);
  }

  private restore(): StoredAuth | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      return raw ? (JSON.parse(raw) as StoredAuth) : null;
    } catch {
      return null;
    }
  }
}
