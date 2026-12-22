import { describe, expect, it } from 'vitest';
import { barPercent, maxOf } from './bars';

describe('bars', () => {
  it('scales against the biggest value', () => {
    expect(barPercent(50, 100)).toBe(50);
    expect(barPercent(100, 100)).toBe(100);
    expect(barPercent(1, 3)).toBe(33.3);
  });

  it('never returns NaN or more than 100', () => {
    expect(barPercent(5, 0)).toBe(0);
    expect(barPercent(0, 10)).toBe(0);
    expect(barPercent(-3, 10)).toBe(0);
    expect(barPercent(Number.NaN, 10)).toBe(0);
    expect(barPercent(200, 100)).toBe(100);
  });

  it('finds the maximum (0 for nothing)', () => {
    expect(maxOf([3, 9, 4])).toBe(9);
    expect(maxOf([])).toBe(0);
  });
});
