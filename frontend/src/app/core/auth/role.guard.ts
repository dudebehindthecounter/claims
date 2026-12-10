import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { UserRole } from '../api/api-types';
import { AuthService } from './auth.service';

export const roleGuard =
  (role: UserRole): CanMatchFn =>
  () => {
    const auth = inject(AuthService);
    return auth.user()?.role === role ? true : inject(Router).parseUrl('/login');
  };
