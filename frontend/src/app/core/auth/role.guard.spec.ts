import { TestBed } from '@angular/core/testing';
import { Router, UrlTree, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { signal } from '@angular/core';
import { AuthService } from './auth.service';
import { roleGuard } from './role.guard';
import { AuthUser, UserRole } from '../api/api-types';

describe('roleGuard', () => {
  const user = signal<AuthUser | null>(null);

  function setUser(role: UserRole | null) {
    user.set(role ? { id: '1', email: 'x@y.z', displayName: 'X', role } : null);
  }

  function run(role: UserRole) {
    return TestBed.runInInjectionContext(() => roleGuard(role)({} as never, [] as never));
  }

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideRouter([]), { provide: AuthService, useValue: { user } }],
    });
  });

  it('allows matching role', () => {
    setUser('ClaimsOfficer');
    expect(run('ClaimsOfficer')).toBe(true);
  });

  it('redirects claimant away from officer area', () => {
    setUser('Claimant');
    const result = run('ClaimsOfficer');
    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/login');
  });

  it('redirects anonymous users to login', () => {
    setUser(null);
    const result = run('Claimant');
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/login');
  });
});
