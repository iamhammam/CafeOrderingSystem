/** The QR code encodes a permanent per-table link. It never contains a session token. */
export function tableUrl(publicBaseUrl: string, tableCode: string): string {
  return `${publicBaseUrl.replace(/\/+$/, '')}/t/${tableCode}`;
}
