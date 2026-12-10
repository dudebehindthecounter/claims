import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

/** Icon, title and message, with an optional call to action projected as content. */
@Component({
  selector: 'app-empty-state',
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="icon" aria-hidden="true"><mat-icon>{{ icon() }}</mat-icon></div>
    <h3>{{ title() }}</h3>
    @if (message()) { <p>{{ message() }}</p> }
    <ng-content />
  `,
  styles: `
    :host { display: flex; flex-direction: column; align-items: center; text-align: center; gap: var(--app-space-2); padding: var(--app-space-6) var(--app-space-4); }
    .icon { width: 56px; height: 56px; border-radius: 50%; display: grid; place-items: center; background: var(--app-color-primary-soft); color: var(--app-color-primary); margin-bottom: var(--app-space-2); }
    h3 { font-size: 16px; font-weight: 600; }
    p { margin: 0 0 var(--app-space-2); max-width: 420px; color: var(--app-color-text-secondary); }
  `,
})
export class EmptyStateComponent {
  readonly icon = input('inbox');
  readonly title = input.required<string>();
  readonly message = input<string | null>(null);
}
