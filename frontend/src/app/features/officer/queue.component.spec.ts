import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { QueueComponent } from './queue.component';
import { OfficerApiService, QueueFilter } from '../../core/api/officer-api.service';

describe('QueueComponent', () => {
  it('the Mine tab asks for open claims only; Unassigned does not', () => {
    const calls: QueueFilter[] = [];
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        {
          provide: OfficerApiService,
          useValue: { queue: (f: QueueFilter) => { calls.push(f); return of({ items: [], page: 1, pageSize: 20, total: 0 }); } },
        },
      ],
    });
    const fixture = TestBed.createComponent(QueueComponent);
    fixture.detectChanges();
    expect(calls[0]).toMatchObject({ assigned: 'unassigned' });
    expect(calls[0].open).toBeUndefined();

    (fixture.componentInstance as unknown as { setTab(t: string): void }).setTab('me');
    expect(calls[1]).toMatchObject({ assigned: 'me', open: true });
  });
});
