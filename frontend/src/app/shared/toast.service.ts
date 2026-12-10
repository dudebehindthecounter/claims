import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';

/** Success feedback as a short snack bar. Errors stay inline (ProblemDetails) and may also be toasted. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private readonly snack = inject(MatSnackBar);

  success(message: string): void {
    this.snack.open(message, 'Dismiss', { duration: 4000, panelClass: 'toast-success', politeness: 'polite' });
  }

  error(message: string): void {
    this.snack.open(message, 'Dismiss', { duration: 6000, panelClass: 'toast-error', politeness: 'assertive' });
  }
}
