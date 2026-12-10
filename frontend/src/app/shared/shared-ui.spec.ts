import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { ClaimPriority, ClaimStatus } from '../core/api/api-types';
import { confirmAction } from './confirm-dialog.component';
import { PriorityBadgeComponent } from './priority-badge.component';
import { StatusChipComponent } from './status-chip.component';

@Component({
  imports: [StatusChipComponent, PriorityBadgeComponent],
  template: `<app-status-chip [status]="status()" /><app-priority-badge [priority]="priority()" [pendingLabel]="pending()" />`,
})
class HostComponent {
  readonly status = signal<ClaimStatus>('UnderReview');
  readonly priority = signal<ClaimPriority>('High');
  readonly pending = signal('Assessing…');
}

describe('status chip and priority badge', () => {
  function render() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('status chip shows the human label with a semantic tone', () => {
    const fixture = render();
    const chip = (fixture.nativeElement as HTMLElement).querySelector('.chip')!;
    expect(chip.textContent?.trim()).toBe('Under review');
    expect(chip.classList).toContain('tone-warning');
    fixture.componentInstance.status.set('Rejected');
    fixture.detectChanges();
    expect(chip.textContent?.trim()).toBe('Rejected');
    expect(chip.classList).toContain('tone-danger');
  });

  it('priority badge marks High and shows pending copy for Unassessed', () => {
    const fixture = render();
    const badge = () => (fixture.nativeElement as HTMLElement).querySelector('.badge')!;
    expect(badge().textContent).toContain('Priority: High');
    expect(badge().classList).toContain('high');
    fixture.componentInstance.priority.set('Unassessed');
    fixture.detectChanges();
    expect(badge().textContent).toContain('Assessing…');
    fixture.componentInstance.pending.set('Not yet assessed');
    fixture.detectChanges();
    expect(badge().textContent).toContain('Not yet assessed');
    expect(badge().classList).toContain('pending');
  });
});

describe('confirmAction', () => {
  it('emits true only when the confirm button is clicked', async () => {
    const dialog = TestBed.inject(MatDialog);
    const results: boolean[] = [];
    confirmAction(dialog, { title: 'Settle claim?', message: 'This closes the claim.', confirmLabel: 'Settle claim',
      details: [{ label: 'Amount', value: '£10.00' }] }).subscribe((r) => results.push(r));
    await new Promise((r) => setTimeout(r));
    const confirm = document.querySelector<HTMLButtonElement>('[data-testid="confirm"]');
    expect(document.body.textContent).toContain('This closes the claim.');
    expect(document.body.textContent).toContain('£10.00');
    confirm!.click();
    await new Promise((r) => setTimeout(r, 300));
    expect(results).toEqual([true]);
  });

  it('emits false when dismissed', async () => {
    const dialog = TestBed.inject(MatDialog);
    const results: boolean[] = [];
    confirmAction(dialog, { title: 'Reject claim?', message: 'This closes the claim.', confirmLabel: 'Reject' }).subscribe((r) => results.push(r));
    await new Promise((r) => setTimeout(r));
    dialog.closeAll();
    await new Promise((r) => setTimeout(r, 300));
    expect(results).toEqual([false]);
  });
});
