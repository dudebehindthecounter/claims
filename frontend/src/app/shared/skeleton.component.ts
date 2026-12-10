import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Pure CSS shimmer placeholder. `rows` lines, or `variant="tiles"` for KPI tiles. */
@Component({
  selector: 'app-skeleton',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'status', 'aria-live': 'polite', '[attr.aria-label]': 'label()', '[class]': '"v-" + variant()' },
  template: `
    @for (i of items(); track i) {
      @if (variant() === 'tiles') {
        <div class="tile"><span class="skeleton w40"></span><span class="skeleton big"></span><span class="skeleton w60"></span></div>
      } @else {
        <div class="line"><span class="skeleton" [style.width.%]="widths[i % widths.length]"></span>
          @if (variant() === 'table') { <span class="skeleton w20"></span><span class="skeleton w15"></span> }</div>
      }
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: var(--app-space-4); }
    :host(.v-table) { padding: var(--app-space-4) var(--app-space-5); }
    :host(.v-tiles) { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); }
    .line { display: flex; gap: var(--app-space-5); align-items: center; }
    .line > .skeleton:first-child { flex: none; }
    .tile { display: flex; flex-direction: column; gap: var(--app-space-3); padding: var(--app-space-5); border: 1px solid var(--app-color-border); border-radius: var(--app-radius-card); background: var(--app-color-surface); }
    .big { height: 28px; width: 70%; }
    .w15 { width: 15%; } .w20 { width: 20%; } .w40 { width: 40%; } .w60 { width: 60%; }
  `,
})
export class SkeletonComponent {
  readonly rows = input(4);
  readonly variant = input<'lines' | 'table' | 'tiles'>('lines');
  readonly label = input('Loading');
  protected readonly widths = [92, 76, 84, 64, 88];
  protected readonly items = computed(() => Array.from({ length: this.rows() }, (_, i) => i));
}
