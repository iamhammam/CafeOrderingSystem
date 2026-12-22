import { toDataURL } from 'qrcode';
import { useEffect, useState } from 'react';
import { useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { ApiError } from '../lib/api';
import type { QrTable } from '../lib/staffTypes';
import { useStaff } from '../staff/StaffContext';

/** Printable QR sheet. Each code links to the table with the current join PIN; after reset the PIN rotates so the URL changes. */
export function ManagerQr() {
  const { t } = useI18n();
  const { ops } = useStaff();
  const [tables, setTables] = useState<QrTable[] | null>(null);
  const [images, setImages] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const list = await ops.qrTables();
        const entries = await Promise.all(
          list.map(async (table) => [table.id, await toDataURL(table.qrUrl, { errorCorrectionLevel: 'M', margin: 1, width: 512 })] as const)
        );
        if (!cancelled) {
          setTables(list);
          setImages(Object.fromEntries(entries));
        }
      } catch (e) {
        if (!cancelled) setError(e instanceof ApiError ? e.code : 'network');
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [ops]);

  return (
    <section>
      <div className="row no-print">
        <div>
          <h1>{t.staff.qrTitle}</h1>
          <p className="muted small">{t.staff.qrHint}</p>
        </div>
        <button type="button" className="btn btn-primary btn-small" onClick={() => window.print()} disabled={!tables}>{t.staff.print}</button>
      </div>

      {error && <p className="notice notice-error">{errorText(t, error)}</p>}
      {!tables && !error && <p className="muted">{t.loading}</p>}

      <section className="qr-grid">
        {tables?.map((table) => (
          <article key={table.id} className="qr-card">
            <h2>{t.table(table.tableNumber)}</h2>
            <p className="muted small">{t.staff.zone}: {table.zone}</p>
            {images[table.id] && <img src={images[table.id]} alt={`QR ${table.tableNumber}`} />}
            <p className="qr-caption">Scan to order · امسح للطلب</p>
            <a className="btn btn-ghost btn-small no-print" href={images[table.id]} download={`table-${table.tableNumber}.png`}>
              {t.staff.download}
            </a>
          </article>
        ))}
      </section>
    </section>
  );
}
