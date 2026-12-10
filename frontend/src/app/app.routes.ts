import { Routes } from '@angular/router';
import { roleGuard } from './core/auth/role.guard';
import { RoleRedirectComponent } from './shell/role-redirect.component';

// Login and the shell are lazy so Material's sidenav, menu and overlay code stays out of the initial bundle.
export const routes: Routes = [
  { path: 'login', title: 'Sign in', loadComponent: () => import('./features/login/login.component').then((m) => m.LoginComponent) },
  {
    path: '',
    loadComponent: () => import('./shell/shell.component').then((m) => m.ShellComponent),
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
