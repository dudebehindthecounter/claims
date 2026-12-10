const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/** Whole-day age as short copy: "Today", "1 day", "3 days". */
export function ageLabel(days: number | null | undefined): string {
  if (days === null || days === undefined) return '–';
  if (days <= 0) return 'Today';
  return days === 1 ? '1 day' : `${days} days`;
}

/** Relative time for timestamps, e.g. "just now", "5 min ago", "3 hours ago", "yesterday", "4 days ago". */
export function relativeTime(iso: string | null | undefined, now: number = Date.now()): string {
  if (!iso) return '';
  const t = Date.parse(iso);
  if (Number.isNaN(t)) return '';
  const diff = Math.max(0, now - t);
  if (diff < MINUTE) return 'just now';
  if (diff < HOUR) return `${Math.floor(diff / MINUTE)} min ago`;
  if (diff < DAY) {
    const h = Math.floor(diff / HOUR);
    return h === 1 ? '1 hour ago' : `${h} hours ago`;
  }
  const d = Math.floor(diff / DAY);
  if (d === 1) return 'yesterday';
  if (d < 30) return `${d} days ago`;
  const m = Math.floor(d / 30);
  if (m < 12) return m === 1 ? '1 month ago' : `${m} months ago`;
  const y = Math.floor(d / 365);
  return y <= 1 ? '1 year ago' : `${y} years ago`;
}

/** Human file size: "820 B", "12 KB", "1.4 MB". */
export function fileSize(bytes: number | null | undefined): string {
  if (bytes === null || bytes === undefined) return '';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/** Up to two initials from a display name: "Olivia Officer" -> "OO", "alice" -> "A". */
export function initials(name: string | null | undefined): string {
  const parts = (name ?? '').trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return '?';
  const first = parts[0][0];
  const last = parts.length > 1 ? parts[parts.length - 1][0] : '';
  return (first + last).toUpperCase();
}

/** Open = not yet closed by a decision. */
export function isOpenStatus(status: string | null | undefined): boolean {
  return !!status && status !== 'Settled' && status !== 'Rejected';
}

/** Mirrors the backend SLA (WorkloadQueries.SlaDays): an open claim older than 14 days. */
export const SLA_DAYS = 14;
export function isOverSla(c: { status: string; ageDays: number }): boolean {
  return isOpenStatus(c.status) && c.ageDays > SLA_DAYS;
}

export const CLAIM_TYPE_ICONS: Record<string, string> = { Motor: 'directions_car', Property: 'home' };
