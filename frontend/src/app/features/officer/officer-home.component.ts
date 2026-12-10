import { ChangeDetectionStrategy, Component } from '@angular/core';

@Component({
  selector: 'app-officer-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: '<h1>Officer area</h1><p>Coming in a later task.</p>',
})
export class OfficerHomeComponent {}
