import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

export interface Crumb {
  label: string;
  link?: string;
}

/** Page title with optional subtitle, breadcrumb, a meta slot ([meta]) and right-aligned actions ([actions]). */
@Component({
  selector: 'app-page-header',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (breadcrumb().length) {
      <nav aria-label="Breadcrumb" class="crumbs">
        <ol>
          @for (c of breadcrumb(); track $index; let last = $last) {
            <li>
              @if (c.link && !last) {
                <a [routerLink]="c.link">{{ c.label }}</a>
              } @else {
                <span [attr.aria-current]="last ? 'page' : null">{{ c.label }}</span>
              }
            </li>
          }
        </ol>
      </nav>
    }
    <div class="row">
      <div class="titles">
        <h1>{{ title() }}</h1>
        <div class="meta"><ng-content select="[meta]" /></div>
        @if (subtitle()) { <p class="subtitle">{{ subtitle() }}</p> }
      </div>
      <div class="actions"><ng-content select="[actions]" /></div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .crumbs ol { list-style: none; display: flex; flex-wrap: wrap; gap: 6px; margin: 0 0 var(--app-space-2); padding: 0; font-size: 13px; color: var(--app-color-text-subtle); }
    .crumbs li + li::before { content: '/'; margin-right: 6px; color: var(--app-color-border-strong); }
    .crumbs a { color: var(--app-color-text-subtle); text-decoration: none; }
    .crumbs a:hover { color: var(--app-color-primary); text-decoration: underline; }
    .row { display: flex; align-items: flex-start; justify-content: space-between; gap: var(--app-space-4); flex-wrap: wrap; }
    .titles { flex: 1 1 320px; display: flex; flex-wrap: wrap; align-items: center; gap: var(--app-space-2) var(--app-space-3); min-width: 0; }
    h1 { font-size: 24px; line-height: 32px; font-weight: 700; }
    .meta { display: contents; }
    .subtitle { flex-basis: 100%; margin: 0; color: var(--app-color-text-subtle); }
    .actions { flex: none; display: flex; gap: var(--app-space-2); align-items: center; flex-wrap: wrap; }
    .actions:empty { display: none; }
  `,
})
export class PageHeaderComponent {
  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly breadcrumb = input<Crumb[]>([]);
}
