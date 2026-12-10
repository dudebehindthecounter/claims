import { ageLabel, fileSize, initials, isOverSla, relativeTime } from './format';

describe('format helpers', () => {
  it('ageLabel uses short day copy', () => {
    expect(ageLabel(0)).toBe('Today');
    expect(ageLabel(1)).toBe('1 day');
    expect(ageLabel(3)).toBe('3 days');
    expect(ageLabel(null)).toBe('–');
  });

  it('relativeTime buckets minutes, hours and days', () => {
    const now = Date.parse('2026-12-10T12:00:00Z');
    expect(relativeTime('2026-12-10T11:59:30Z', now)).toBe('just now');
    expect(relativeTime('2026-12-10T11:55:00Z', now)).toBe('5 min ago');
    expect(relativeTime('2026-12-10T09:00:00Z', now)).toBe('3 hours ago');
    expect(relativeTime('2026-12-09T10:00:00Z', now)).toBe('yesterday');
    expect(relativeTime('2026-12-06T12:00:00Z', now)).toBe('4 days ago');
    expect(relativeTime('', now)).toBe('');
  });

  it('fileSize scales units', () => {
    expect(fileSize(800)).toBe('800 B');
    expect(fileSize(12 * 1024)).toBe('12 KB');
    expect(fileSize(1.5 * 1024 * 1024)).toBe('1.5 MB');
  });

  it('initials takes first and last name', () => {
    expect(initials('Olivia Officer')).toBe('OO');
    expect(initials('alice')).toBe('A');
    expect(initials('')).toBe('?');
  });

  it('isOverSla needs an open claim older than 14 days', () => {
    expect(isOverSla({ status: 'UnderReview', ageDays: 15 })).toBe(true);
    expect(isOverSla({ status: 'UnderReview', ageDays: 14 })).toBe(false);
    expect(isOverSla({ status: 'Settled', ageDays: 40 })).toBe(false);
  });
});
