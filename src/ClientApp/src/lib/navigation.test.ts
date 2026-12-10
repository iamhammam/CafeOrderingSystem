import { describe, expect, it } from 'vitest';
import { safeNext } from './navigation';

describe('safeNext', () => {
  it('accepts same-site paths', () => {
    expect(safeNext('/manager/qr')).toBe('/manager/qr');
    expect(safeNext('/a?b=c#d')).toBe('/a?b=c#d');
  });

  it('rejects anything that could leave the site', () => {
    for (const bad of ['//evil.example', 'https://evil.example', 'javascript:alert(1)', '/\\evil.example', 'evil', '', null]) {
      expect(safeNext(bad)).toBe('/manager/qr');
    }
  });
});
