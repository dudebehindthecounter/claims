import { formatCurrency } from '@angular/common';
import { Pipe, PipeTransform } from '@angular/core';

/** The single money format for the app: GBP (Assumption 1), e.g. £1,000.00. */
@Pipe({ name: 'gbp' })
export class GbpPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return value === null || value === undefined ? '' : formatCurrency(value, 'en-GB', '£', 'GBP', '1.2-2');
  }
}
