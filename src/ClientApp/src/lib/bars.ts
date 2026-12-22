/** Width (0-100) of a bar relative to the biggest value; never NaN, never above 100. */
export function barPercent(value: number, max: number): number {
  if (!Number.isFinite(value) || !Number.isFinite(max) || max <= 0 || value <= 0) return 0;
  return Math.min(100, Math.round((value / max) * 1000) / 10);
}

export function maxOf(values: number[]): number {
  return values.reduce((max, v) => (v > max ? v : max), 0);
}
