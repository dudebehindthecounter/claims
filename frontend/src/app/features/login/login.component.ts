import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { AuthService } from '../../core/auth/auth.service';
import { PRODUCT_NAME } from '../../core/title.strategy';
import { initials } from '../../shared/format';

interface DemoUser {
  email: string;
  name: string;
  description: string;
}

interface UserGroup {
  title: string;
  users: DemoUser[];
}

@Component({
  selector: 'app-login',
  imports: [MatIconModule, MatProgressBarModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="split">
      <section class="brand" aria-label="About">
        <div class="logo"><span class="mark" aria-hidden="true"><mat-icon>shield</mat-icon></span>{{ product }}</div>
        <div class="pitch">
          <h1>Claims handled clearly, from first notice to settlement.</h1>
          <p>Submit and track claims, triage them automatically, and keep liability visible across every market.</p>
          <ul>
            <li><mat-icon aria-hidden="true">bolt</mat-icon>Automatic triage on submission</li>
            <li><mat-icon aria-hidden="true">forum</mat-icon>Information requests and documents in one place</li>
            <li><mat-icon aria-hidden="true">insights</mat-icon>Live workload and liability reporting</li>
          </ul>
        </div>
        <p class="small">Demo environment. No passwords needed.</p>
      </section>

      <main class="panel">
        <div class="card picker">
          @if (busy()) { <mat-progress-bar mode="indeterminate" aria-label="Signing in" /> }
          <div class="card-body">
            <h2>Choose a demo user</h2>
            <p class="muted">Sign in as a claimant or a claims officer to explore each side of the platform.</p>
            @if (error()) {
              <p role="alert" class="alert"><mat-icon aria-hidden="true">error_outline</mat-icon>{{ error() }}</p>
            }
            @for (g of groups; track g.title) {
              <h3 class="group">{{ g.title }}</h3>
              <ul class="users">
                @for (u of g.users; track u.email) {
                  <li>
                    <button type="button" class="user" [disabled]="busy()" (click)="signIn(u.email)" [attr.aria-label]="'Sign in as ' + u.name + ', ' + u.description">
                      <span class="avatar" aria-hidden="true">{{ initialsOf(u.name) }}</span>
                      <span class="text"><span class="name">{{ u.name }}</span><span class="email">{{ u.email }}</span><span class="desc">{{ u.description }}</span></span>
                      <mat-icon class="go" aria-hidden="true">arrow_forward</mat-icon>
                    </button>
                  </li>
                }
              </ul>
            }
          </div>
        </div>
      </main>
    </div>
  `,
  styles: `
    .split { min-height: 100vh; display: grid; grid-template-columns: minmax(0, 5fr) minmax(0, 6fr); }
    .brand { display: flex; flex-direction: column; justify-content: space-between; gap: 32px; padding: 40px 48px; color: var(--app-color-brand-text);
      background: radial-gradient(circle at 20% 10%, var(--app-color-brand-glow), transparent 50%), var(--app-color-brand-gradient); }
    .logo { display: flex; align-items: center; gap: 10px; font-weight: 700; font-size: 18px; color: var(--app-color-on-primary); }
    .mark { width: 36px; height: 36px; border-radius: 9px; display: grid; place-items: center; background: var(--app-color-primary); }
    h1 { color: var(--app-color-on-primary); font-size: 32px; line-height: 1.2; font-weight: 700; max-width: 460px; }
    .pitch p { font-size: 16px; line-height: 1.6; max-width: 460px; color: var(--app-color-sidebar-text); }
    .pitch ul { list-style: none; padding: 0; margin: 24px 0 0; display: grid; gap: 12px; }
    .pitch li { display: flex; align-items: center; gap: 10px; }
    .pitch mat-icon { color: var(--app-color-sidebar-accent); }
    .small { font-size: 13px; color: var(--app-color-sidebar-muted); margin: 0; }
    .panel { display: grid; place-items: center; padding: 32px 16px; }
    .picker { width: 100%; max-width: 480px; overflow: hidden; }
    h2 { font-size: 22px; font-weight: 700; }
    .picker > .card-body > p.muted { margin: 4px 0 16px; }
    .alert { margin-bottom: 16px; }
    .group { margin: 20px 0 8px; font-size: 12px; font-weight: 600; text-transform: uppercase; letter-spacing: 0.06em; color: var(--app-color-text-secondary); }
    .users { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
    .user { width: 100%; display: flex; align-items: center; gap: 12px; padding: 12px; text-align: left; font: inherit; color: inherit; cursor: pointer;
      background: var(--app-color-surface); border: 1px solid var(--app-color-border); border-radius: var(--app-radius-control); transition: border-color 0.15s, background 0.15s; }
    .user:hover:not(:disabled) { border-color: var(--app-color-primary-border); background: var(--app-color-primary-soft); }
    .user:disabled { opacity: 0.6; cursor: progress; }
    .avatar { width: 40px; height: 40px; flex: none; border-radius: 50%; display: grid; place-items: center; font-weight: 700; background: var(--app-color-primary-soft); color: var(--app-color-primary-strong); }
    .text { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .name { font-weight: 600; }
    .email { font-size: 13px; color: var(--app-color-text-secondary); overflow-wrap: anywhere; }
    .desc { font-size: 12px; color: var(--app-color-text-secondary); margin-top: 2px; }
    .go { color: var(--app-color-text-secondary); }
    @media (max-width: 899.98px) {
      .split { grid-template-columns: 1fr; }
      .brand { padding: 24px; gap: 16px; }
      .pitch ul, .small { display: none; }
      h1 { font-size: 22px; }
    }
  `,
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly product = PRODUCT_NAME;

  protected readonly groups: UserGroup[] = [
    {
      title: 'Claimants',
      users: [
        { email: 'alice@claimant.demo', name: 'Alice', description: 'Policyholder: submits and tracks her own claims' },
        { email: 'bob@claimant.demo', name: 'Bob', description: 'Policyholder: submits and tracks his own claims' },
      ],
    },
    {
      title: 'Claims officers',
      users: [
        { email: 'olivia@officer.demo', name: 'Olivia', description: 'Claims officer: works the queue and makes decisions' },
        { email: 'omar@officer.demo', name: 'Omar', description: 'Claims officer: works the queue and makes decisions' },
      ],
    },
  ];
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected initialsOf(name: string): string {
    return initials(name);
  }

  protected signIn(email: string): void {
    this.busy.set(true);
    this.error.set('');
    this.auth.login(email).subscribe({
      next: () => void this.router.navigateByUrl('/'),
      error: () => {
        this.busy.set(false);
        this.error.set('Sign in failed. Is the API running on port 5080?');
      },
    });
  }
}
