import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatToolbarModule } from '@angular/material/toolbar';
import { NotificationsBellComponent } from '../shared/notifications-bell.component';
import { AuthService } from '../core/auth/auth.service';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, NotificationsBellComponent, MatToolbarModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-toolbar color="primary">
      <span>Claims</span>
      <span class="spacer"></span>
      @if (auth.user()) {
        <app-notifications-bell />
      }
      @if (auth.user(); as user) {
        <span class="who">{{ user.displayName }} ({{ roleLabel(user.role) }})</span>
        <button mat-button type="button" (click)="logout()">Log out</button>
      }
    </mat-toolbar>
    <main><router-outlet /></main>
  `,
  styles: `
    .spacer { flex: 1 1 auto; }
    .who { margin-right: 12px; }
    main { padding: 16px; }
  `,
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected roleLabel(role: string): string {
    return role === 'ClaimsOfficer' ? 'Claims officer' : role;
  }

  protected logout(): void {
    this.auth.logout();
    void this.router.navigateByUrl('/login');
  }
}
