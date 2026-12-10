import { HttpErrorResponse } from '@angular/common/http';

/** Extracts the ProblemDetails `title` from an HTTP error, with a generic fallback. */
export function problemMessage(err: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (err instanceof HttpErrorResponse) {
    const title = (err.error as { title?: unknown } | null)?.title;
    if (typeof title === 'string' && title.trim()) return title;
  }
  return fallback;
}
