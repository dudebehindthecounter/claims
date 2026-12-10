import { Routes } from '@angular/router';
import { roleGuard } from './core/auth/role.guard';
import { LoginComponent } from './features/login/login.component';
import { RoleRedirectComponent } from './shell/role-redirect.component';
import { ShellComponent } from './shell/shell.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  {
    path: '',
    component: ShellComponent,
    children: [
      { path: '', pathMatch: 'full', component: RoleRedirectComponent },
      {
        path: 'claimant',
        canMatch: [roleGuard('Claimant')],
        loadChildren: () => import('./features/claimant/claimant.routes').then((m) => m.CLAIMANT_ROUTES),
      },
      {
        path: 'officer',
        canMatch: [roleGuard('ClaimsOfficer')],
        loadChildren: () => import('./features/officer/officer.routes').then((m) => m.OFFICER_ROUTES),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
