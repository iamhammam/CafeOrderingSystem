import { describe, expect, it } from 'vitest';
import { tableUrl } from './qr';

describe('tableUrl', () => {
  it('builds the table link with the current join PIN', () => {
    expect(tableUrl('https://cafe.example', 'k3p9x2m7qa4b', '123456')).toBe('https://cafe.example/t/k3p9x2m7qa4b?pin=123456');
  });

  it('tolerates trailing slashes', () => {
    expect(tableUrl('https://cafe.example///', 'abc', '123456')).toBe('https://cafe.example/t/abc?pin=123456');
  });
});
