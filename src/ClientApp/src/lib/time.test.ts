import { describe, expect, it } from 'vitest';
import { addDays, dateInputValue, formatAge, formatDuration } from './time';

describe('formatAge', () => {
  it('shows minutes and hours', () => {
    expect(formatAge(0)).toBe('<1 min');
    expect(formatAge(59_000)).toBe('<1 min');
    expect(formatAge(5 * 60_000)).toBe('5 min');
    expect(formatAge(65 * 60_000)).toBe('1 h 05 min');
    expect(formatAge(-5000)).toBe('<1 min');
  });
});

describe('formatDuration', () => {
  it('formats seconds, minutes and hours', () => {
    expect(formatDuration(45)).toBe('45s');
    expect(formatDuration(270)).toBe('4m 30s');
    expect(formatDuration(3900)).toBe('1h 05m');
  });

  it('shows a dash when there is no data', () => {
    expect(formatDuration(null)).toBe('–');
    expect(formatDuration(undefined)).toBe('–');
    expect(formatDuration(Number.NaN)).toBe('–');
  });
});

describe('dates', () => {
  it('formats and shifts local dates', () => {
    expect(dateInputValue(new Date(2026, 11, 7))).toBe('2026-12-07');
    expect(addDays('2026-12-07', -6)).toBe('2026-12-01');
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02');
  });
});
