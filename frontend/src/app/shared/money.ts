import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/** Amount with at most 2 decimal places; positive by default, `allowZero` permits 0 (e.g. reserve). */
export function moneyValidator(opts: { allowZero?: boolean } = {}): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const v = control.value as number | null;
    if (v === null || v === undefined || (v as unknown) === '') return null; // `required` handles empty
    if (opts.allowZero ? v < 0 : !(v > 0)) return { positive: true };
    return /^\d+(\.\d{1,2})?$/.test(String(v)) ? null : { decimals: true };
  };
}
