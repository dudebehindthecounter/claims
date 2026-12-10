import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { AuthService } from '../../core/auth/auth.service';

interface DemoUser {
  email: string;
  label: string;
}

@Component({
  selector: 'app-login',
  imports: [MatCardModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card class="card">
      <mat-card-header><mat-card-title>Sign in as a demo user</mat-card-title></mat-card-header>
      <mat-card-content>
        <ul class="users">
          @for (u of users; track u.email) {
            <li>
              <button mat-flat-button type="button" [disabled]="busy()" (click)="signIn(u.email)">
                {{ u.label }}
              </button>
            </li>
          }
        </ul>
        @if (error()) {
          <p role="alert" class="error">{{ error() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .card { max-width: 420px; margin: 48px auto; }
    .users { list-style: none; padding: 0; display: grid; gap: 12px; }
    .users button { width: 100%; }
    .error { color: #b3261e; }
  `,
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly users: DemoUser[] = [
    { email: 'alice@claimant.demo', label: 'Alice (Claimant) - alice@claimant.demo' },
    { email: 'bob@claimant.demo', label: 'Bob (Claimant) - bob@claimant.demo' },
    { email: 'olivia@officer.demo', label: 'Olivia (Claims officer) - olivia@officer.demo' },
    { email: 'omar@officer.demo', label: 'Omar (Claims officer) - omar@officer.demo' },
  ];
  protected readonly busy = signal(false);
  protected readonly error = signal('');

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
