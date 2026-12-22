import { toDataURL } from 'qrcode';
import { useEffect, useState } from 'react';
import { Navigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthProvider';
import { LanguageToggle, useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { ApiError, staffApi } from '../lib/api';
import type { QrTable } from '../lib/types';

/** Printable QR sheet. Each code links to the table's permanent address; it never contains a session token. */
export function ManagerQr() {
  const { t } = useI18n();
  const { auth, logout } = useAuth();
  const [tables, setTables] = useState<QrTable[] | null>(null);
  const [images, setImages] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);

  const token = auth?.token;
  const isManager = auth?.user.role === 'Manager';

  useEffect(() => {
    if (!token || !isManager) return;
    let cancelled = false;
    (async () => {
      try {
        const list = await staffApi.qrTables(token);
        const entries = await Promise.all(
          list.map(async (table) => [table.id, await toDataURL(table.qrUrl, { errorCorrectionLevel: 'M', margin: 1, width: 512 })] as const)
        );
        if (!cancelled) {
          setTables(list);
          setImages(Object.fromEntries(entries));
        }
      } catch (e) {
        if (!cancelled) {
          if (e instanceof ApiError && e.status === 401) logout();
          setError(e instanceof ApiError ? e.code : 'network');
        }
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [token, isManager, logout]);

  if (!auth) return <Navigate to="/staff/login?next=/manager/qr" replace />;
  if (!isManager) {
    return (
      <main className="page page-centered">
        <div className="card centered-card">
          <p>{t.staff.managersOnly}</p>
          <button type="button" className="btn btn-ghost" onClick={logout}>{t.staff.signOut}</button>
        </div>
      </main>
    );
  }

  return (
    <main className="page page-wide">
      <header className="topbar no-print">
        <div>
          <h1>{t.staff.qrTitle}</h1>
          <p className="muted small">{t.staff.qrHint}</p>
        </div>
        <div className="row-gap">
          <button type="button" className="btn btn-primary btn-small" onClick={() => window.print()} disabled={!tables}>{t.staff.print}</button>
          <LanguageToggle />
          <button type="button" className="btn btn-ghost btn-small" onClick={logout}>{t.staff.signOut}</button>
        </div>
      </header>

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
    </main>
  );
}
