/** Only same-site paths are accepted as a post-login destination (no open redirect). */
export function safeNext(next: string | null, fallback = '/manager/qr'): string {
  return next && next.startsWith('/') && !next.startsWith('//') && !next.includes('\\') ? next : fallback;
}
