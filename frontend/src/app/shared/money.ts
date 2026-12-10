import { AbstractControl, ValidationErrors } from '@angular/forms';

/** Positive amount with at most 2 decimal places. */
export function moneyValidator(control: AbstractControl): ValidationErrors | null {
  const v = control.value as number | null;
  if (v === null || v === undefined || (v as unknown) === '') return null; // `required` handles empty
  if (!(v > 0)) return { positive: true };
  return /^\d+(\.\d{1,2})?$/.test(String(v)) ? null : { decimals: true };
}
