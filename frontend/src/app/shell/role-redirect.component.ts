import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';

@Component({
  selector: 'app-role-redirect',
  template: '',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RoleRedirectComponent {
  constructor() {
    const role = inject(AuthService).user()?.role;
    const target = role === 'Claimant' ? '/claimant' : role === 'ClaimsOfficer' ? '/officer' : '/login';
    void inject(Router).navigateByUrl(target, { replaceUrl: true });
  }
}
