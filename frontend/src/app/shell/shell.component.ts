import { ChangeDetectionStrategy, Component, computed, inject, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { BreakpointObserver } from '@angular/cdk/layout';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatSidenav, MatSidenavContent, MatSidenavModule } from '@angular/material/sidenav';
import { filter, map } from 'rxjs';
import { NotificationsBellComponent } from '../shared/notifications-bell.component';
import { AuthService } from '../core/auth/auth.service';
import { AppTitleStrategy, PRODUCT_NAME } from '../core/title.strategy';
import { initials } from '../shared/format';

interface NavItem {
  label: string;
  icon: string;
  link: string;
  active: (url: string) => boolean;
}

const CLAIMANT_NAV: NavItem[] = [
  { label: 'My claims', icon: 'folder_open', link: '/claimant', active: (u) => u.startsWith('/claimant') && !u.startsWith('/claimant/new') },
  { label: 'New claim', icon: 'add_circle_outline', link: '/claimant/new', active: (u) => u.startsWith('/claimant/new') },
];
const OFFICER_NAV: NavItem[] = [
  { label: 'Claims queue', icon: 'inbox', link: '/officer', active: (u) => u.startsWith('/officer') && !u.startsWith('/officer/dashboard') },
  { label: 'Dashboard', icon: 'insights', link: '/officer/dashboard', active: (u) => u.startsWith('/officer/dashboard') },
];

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, NotificationsBellComponent, MatSidenavModule, MatButtonModule, MatIconModule, MatMenuModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-sidenav-container class="container">
      <mat-sidenav #drawer class="sidebar" [mode]="mobile() ? 'over' : 'side'" [opened]="!mobile()" [fixedInViewport]="mobile()">
        <a class="brand" routerLink="/" (click)="closeOnMobile()">
          <span class="mark" aria-hidden="true"><mat-icon>shield</mat-icon></span>
          <span>{{ product }}</span>
        </a>
        <nav aria-label="Main">
          <p class="nav-label">{{ areaLabel() }}</p>
          @for (item of nav(); track item.link) {
            <a class="nav-item" [class.active]="item.active(url())" [attr.aria-current]="item.active(url()) ? 'page' : null"
               [routerLink]="item.link" (click)="closeOnMobile()">
              <mat-icon aria-hidden="true">{{ item.icon }}</mat-icon><span>{{ item.label }}</span>
            </a>
          }
        </nav>
        <p class="foot">Demo environment</p>
      </mat-sidenav>

      <mat-sidenav-content class="content">
        <header class="topbar">
          @if (mobile()) {
            <button mat-icon-button type="button" aria-label="Open navigation" (click)="drawer.toggle()"><mat-icon>menu</mat-icon></button>
          }
          <div class="context">
            <span class="area">{{ areaLabel() }}</span>
            <span class="page-name">{{ titles.pageTitle() }}</span>
          </div>
          @if (auth.user(); as user) {
            <app-notifications-bell />
            <button mat-button type="button" class="user" [matMenuTriggerFor]="userMenu" [attr.aria-label]="'Account menu for ' + user.displayName">
              <span class="avatar" aria-hidden="true">{{ userInitials() }}</span>
              <span class="who"><span class="name">{{ user.displayName }}</span><span class="role">{{ roleLabel(user.role) }}</span></span>
              <mat-icon class="caret" iconPositionEnd aria-hidden="true">expand_more</mat-icon>
            </button>
            <mat-menu #userMenu="matMenu" xPosition="before" class="app-menu">
              <div class="menu-head">
                <span class="avatar lg" aria-hidden="true">{{ userInitials() }}</span>
                <span><strong>{{ user.displayName }}</strong><br /><span class="muted">{{ user.email }}</span><br /><span class="muted">{{ roleLabel(user.role) }}</span></span>
              </div>
              <button mat-menu-item type="button" (click)="logout()"><mat-icon>logout</mat-icon><span>Sign out</span></button>
            </mat-menu>
          }
        </header>
        <main id="main"><router-outlet /></main>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    .container { height: 100%; background: var(--app-color-bg); }
    .sidebar { width: var(--app-sidebar-width); background: var(--app-color-sidebar-bg); color: var(--app-color-sidebar-text); border-right: 0; border-radius: 0; display: flex; }
    .sidebar ::ng-deep .mat-drawer-inner-container { display: flex; flex-direction: column; }
    .brand { display: flex; align-items: center; gap: 10px; height: 64px; padding: 0 20px; color: var(--app-color-on-primary); text-decoration: none; font-weight: 700; font-size: 16px; }
    .mark { width: 32px; height: 32px; border-radius: 8px; display: grid; place-items: center; background: var(--app-color-primary); color: var(--app-color-on-primary); }
    .mark mat-icon { font-size: 20px; width: 20px; height: 20px; }
    nav { padding: 8px 12px; display: flex; flex-direction: column; gap: 2px; flex: 1; }
    .nav-label { margin: 8px 8px; font-size: 11px; font-weight: 600; letter-spacing: 0.06em; text-transform: uppercase; color: var(--app-color-sidebar-muted); }
    .nav-item { display: flex; align-items: center; gap: 12px; padding: 9px 12px; border-radius: var(--app-radius-control); color: var(--app-color-sidebar-text); text-decoration: none; font-weight: 500; }
    .nav-item:hover { background: var(--app-color-sidebar-hover-bg); color: var(--app-color-sidebar-text-active); }
    .nav-item.active { background: var(--app-color-sidebar-active-bg); color: var(--app-color-sidebar-text-active); box-shadow: inset 3px 0 0 var(--app-color-sidebar-accent); }
    .nav-item mat-icon { font-size: 20px; width: 20px; height: 20px; }
    .nav-item:focus-visible, .brand:focus-visible { outline-color: var(--app-color-sidebar-accent); }
    .foot { margin: 0; padding: 16px 20px; font-size: 12px; color: var(--app-color-sidebar-muted); }
    .content { display: flex; flex-direction: column; }
    .topbar { position: sticky; top: 0; z-index: 3; display: flex; align-items: center; gap: 8px; height: 64px; padding: 0 24px; background: var(--app-color-surface-glass); backdrop-filter: blur(6px); border-bottom: 1px solid var(--app-color-border); }
    .context { flex: 1; min-width: 0; display: flex; flex-direction: column; line-height: 1.2; }
    .area { font-size: 12px; color: var(--app-color-text-secondary); }
    .page-name { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .user { height: 44px; padding: 0 8px; --mat-button-text-label-text-color: var(--app-color-text); }
    .avatar { width: 32px; height: 32px; border-radius: 50%; display: inline-grid; place-items: center; background: var(--app-color-primary-soft); color: var(--app-color-primary-strong); font-size: 13px; font-weight: 700; flex: none; }
    .avatar.lg { width: 40px; height: 40px; }
    .who { display: inline-flex; flex-direction: column; align-items: flex-start; margin-left: 8px; line-height: 1.2; text-align: left; }
    .name { font-weight: 600; } .role { font-size: 12px; font-weight: 400; color: var(--app-color-text-secondary); }
    .caret { margin: 0 0 0 4px; }
    .menu-head { display: flex; gap: 12px; padding: 12px 16px; border-bottom: 1px solid var(--app-color-border); margin-bottom: 4px; font-size: 13px; line-height: 1.4; }
    main { padding: 24px; flex: 1; }
    @media (max-width: 1279.98px) { main { padding: 20px 16px; } }
    @media (max-width: 959.98px) { .topbar { padding: 0 8px 0 4px; } }
    @media (max-width: 599.98px) { .who, .caret, .area { display: none; } }
  `,
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  protected readonly titles = inject(AppTitleStrategy);
  private readonly router = inject(Router);
  private readonly drawer = viewChild.required<MatSidenav>('drawer');
  private readonly content = viewChild(MatSidenavContent);
  protected readonly product = PRODUCT_NAME;

  protected readonly mobile = toSignal(
    inject(BreakpointObserver).observe('(max-width: 959.98px)').pipe(map((s) => s.matches)),
    { initialValue: false },
  );
  protected readonly url = toSignal(
    this.router.events.pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd), map((e) => e.urlAfterRedirects)),
    { initialValue: this.router.url },
  );
  protected readonly nav = computed(() => (this.auth.user()?.role === 'ClaimsOfficer' ? OFFICER_NAV : CLAIMANT_NAV));
  protected readonly areaLabel = computed(() => (this.auth.user()?.role === 'ClaimsOfficer' ? 'Claims officer workspace' : 'Claimant portal'));
  protected readonly userInitials = computed(() => initials(this.auth.user()?.displayName));

  protected roleLabel(role: string): string {
    return role === 'ClaimsOfficer' ? 'Claims officer' : role;
  }

  constructor() {
    // The sidenav content is the scroll container, so reset it on each navigation (the router only scrolls the window).
    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe(() => this.content()?.scrollTo({ top: 0 }));
  }

  protected closeOnMobile(): void {
    if (this.mobile()) void this.drawer().close();
  }

  protected logout(): void {
    this.auth.logout();
    void this.router.navigateByUrl('/login');
  }
}
