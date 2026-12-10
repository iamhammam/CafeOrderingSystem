import { describe, expect, it } from 'vitest';
import { formatMoney } from './money';

describe('formatMoney', () => {
  it('always shows three decimals (fils)', () => {
    expect(formatMoney(11.165, 'JOD', 'en')).toBe('11.165 JOD');
    expect(formatMoney(2, 'JOD', 'en')).toBe('2.000 JOD');
  });

  it('uses the Arabic currency symbol for JOD', () => {
    expect(formatMoney(11.165, 'JOD', 'ar')).toBe('11.165 د.أ');
    expect(formatMoney(1, 'USD', 'ar')).toBe('1.000 USD');
  });

  it('hides floating point noise', () => {
    expect(formatMoney(0.1 + 0.2, 'JOD', 'en')).toBe('0.300 JOD');
    expect(formatMoney(2.0000000001, 'JOD', 'en')).toBe('2.000 JOD');
  });
});
