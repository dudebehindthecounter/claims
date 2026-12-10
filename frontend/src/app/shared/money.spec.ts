import { FormControl } from '@angular/forms';
import { moneyValidator } from './money';

describe('moneyValidator', () => {
  const check = (v: number, allowZero: boolean) => moneyValidator({ allowZero })(new FormControl(v));

  it('reserve (allowZero) is valid at 0, invalid at -1 and 3 dp', () => {
    expect(check(0, true)).toBeNull();
    expect(check(12.5, true)).toBeNull();
    expect(check(-1, true)).toEqual({ positive: true });
    expect(check(1.234, true)).toEqual({ decimals: true });
  });

  it('default (settle, claim) is invalid at 0', () => {
    expect(check(0, false)).toEqual({ positive: true });
    expect(check(0.01, false)).toBeNull();
  });
});
