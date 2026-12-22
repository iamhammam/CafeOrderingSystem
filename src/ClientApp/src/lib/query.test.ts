import { describe, expect, it } from 'vitest';
import { buildQuery } from './query';

describe('buildQuery', () => {
  it('skips empty values and encodes the rest', () => {
    expect(buildQuery({ a: '1', b: '', c: null, d: undefined, e: 'x y&z' })).toBe('?a=1&e=x%20y%26z');
  });

  it('returns an empty string when nothing is left', () => {
    expect(buildQuery({})).toBe('');
    expect(buildQuery({ a: '' })).toBe('');
  });

  it('keeps zero as a value', () => {
    expect(buildQuery({ page: 0 })).toBe('?page=0');
  });
});
