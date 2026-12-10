import { describe, expect, it } from 'vitest';
import { tableUrl } from './qr';

describe('tableUrl', () => {
  it('builds the permanent table link', () => {
    expect(tableUrl('https://cafe.example', 'k3p9x2m7qa4b')).toBe('https://cafe.example/t/k3p9x2m7qa4b');
  });

  it('tolerates trailing slashes', () => {
    expect(tableUrl('https://cafe.example///', 'abc')).toBe('https://cafe.example/t/abc');
  });
});
