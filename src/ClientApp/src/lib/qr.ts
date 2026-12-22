/** The QR code encodes a per-table link with the current join PIN. After reset the PIN rotates, so the URL changes. */
export function tableUrl(publicBaseUrl: string, tableCode: string, sessionSecret?: string): string {
  return `${publicBaseUrl.replace(/\/+$/, '')}/t/${tableCode}${sessionSecret ? `?pin=${sessionSecret}` : ''}`;
}
