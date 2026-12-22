import { useState, useEffect, useRef } from 'react';
import { useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { formatMoney } from '../lib/money';
import { useStaff } from './StaffContext';
import { useLive } from './useLive';
import { useResource } from './useResource';

type ReasonTarget =
  | { kind: 'cancelOrder'; orderId: string }
  | { kind: 'cancelItem'; orderId: string; itemId: string }
  | { kind: 'rejectCliq' };

/** Everything a waiter/cashier does at one table: see the bill, settle it, serve, cancel, reset. */
export function TableDrawer({ tableId, onClose, onChanged }: { tableId: string; onClose: () => void; onChanged: () => void }) {
  const { t, lang } = useI18n();
  const { ops, run, subscribe } = useStaff();
  const detail = useResource(() => ops.tableDetail(tableId), [ops, tableId]);
  useLive(subscribe, detail.reload);
  const [reasonTarget, setReasonTarget] = useState<ReasonTarget | null>(null);
  const [reason, setReason] = useState('');
  const [reference, setReference] = useState('');
  const [isClosing, setIsClosing] = useState(false);
  const [isMounted, setIsMounted] = useState(false);
  const backdropRef = useRef<HTMLDivElement>(null);
  const sheetRef = useRef<HTMLDivElement>(null);

  // Mount animation
  useEffect(() => {
    setIsMounted(true);
    return () => { setIsMounted(false); };
  }, []);

  // Handle closing animation
  const handleClose = () => {
    setIsClosing(true);
    // Wait for animation to complete before calling onClose
    setTimeout(() => onClose(), 200);
  };

  const handleBackdropClick = (e: React.MouseEvent<HTMLDivElement>) => {
    if (e.target === e.currentTarget) {
      handleClose();
    }
  };

  const d = detail.data;
  const money = (v: number, currency = 'JOD') => formatMoney(v, currency, lang);
  const act = async (action: () => Promise<unknown>, success?: string) => {
    const ok = await run(action, success);
    if (ok) {
      await detail.reload();
      onChanged();
    }
    return ok;
  };

  const submitReason = async () => {
    if (!reasonTarget || !reason.trim()) return;
    const text = reason.trim();
    const ok = await act(() => {
      if (reasonTarget.kind === 'cancelOrder') return ops.cancelOrder(reasonTarget.orderId, text);
      if (reasonTarget.kind === 'cancelItem') return ops.cancelItem(reasonTarget.orderId, reasonTarget.itemId, text);
      return ops.rejectCliq(tableId, text);
    });
    if (ok) {
      setReasonTarget(null);
      setReason('');
    }
    return ok;
  };

  const invoice = d?.invoice ?? null;
  const ordersOpen = d?.sessionStatus === 'Active';

  // Backdrop styles with spring animation
  const backdropStyle: React.CSSProperties = {
    opacity: isClosing ? 0 : 1,
    transition: 'opacity var(--duration-fast) var(--ease-out-cubic)',
  };

  // Sheet styles with spring animation
  const sheetStyle: React.CSSProperties = {
    transform: isClosing ? 'translateY(100%)' : isMounted ? 'translateY(0)' : 'translateY(100%)',
    transition: 'transform var(--duration-slow) var(--ease-spring)',
  };

  return (
    <div
      ref={backdropRef}
      className="sheet-backdrop"
      role="dialog"
      aria-modal="true"
      onClick={handleBackdropClick}
      style={backdropStyle}
    >
      <div
        ref={sheetRef}
        className="sheet sheet-wide"
        onClick={(e) => e.stopPropagation()}
        style={sheetStyle}
      >
        <header className="sheet-header">
          <h2>{d ? t.ops.kitchen.table(d.tableNumber) : t.loading} {d && <span className="muted small">· {d.zone} · {t.ops.labels.tableStatus[d.status]}</span>}</h2>
          <button type="button" className="btn btn-ghost btn-small" onClick={handleClose}>{t.ops.floor.close}</button>
        </header>

        {detail.error && <p className="notice notice-error">{errorText(t, detail.error)}</p>}
        {d && !d.sessionStatus && <p className="muted">{t.ops.floor.noSession}</p>}

        {d?.sessionStatus && (
          <>
            {d.joinPin && <p className="muted small">{t.ops.floor.pin}: <span className="mono">{d.joinPin}</span></p>}

            {d.serviceRequests.filter((r) => r.status === 'Pending' || r.status === 'Acknowledged').map((r) => (
              <p key={r.id} className="notice">🔔 {t.ops.labels.serviceTypes[r.type]}{r.note ? ` - ${r.note}` : ''}</p>
            ))}

            <h3>{t.ops.floor.orders}</h3>
            {d.orders.length === 0 && <p className="muted">{t.ops.common.empty}</p>}
            <ul className="card-list">
              {d.orders.map((o) => (
                <li key={o.id} className="card">
                  <div className="row">
                    <span className={`chip chip-${o.status}`}>{t.orders.status[o.status]}</span>
                    <span className="row-gap">
                      {o.status === 'Ready' && <button type="button" className="btn btn-primary btn-small" onClick={() => void act(() => ops.serveOrder(o.id))}>{t.ops.floor.serve}</button>}
                      {ordersOpen && (o.status === 'Pending' || o.status === 'Preparing' || o.status === 'Ready') && (
                        <button type="button" className="btn btn-ghost btn-small" onClick={() => { setReasonTarget({ kind: 'cancelOrder', orderId: o.id }); setReason(''); }}>{t.ops.floor.cancelOrder}</button>
                      )}
                    </span>
                  </div>
                  <ul className="plain-list">
                    {o.items.map((i) => (
                      <li key={i.id} className={i.isCancelled ? 'is-cancelled' : ''}>
                        <span>{i.quantity} × {i.name}{i.notes ? ` - “${i.notes}”` : ''}</span>
                        <span className="row-gap">
                          <span className="muted">{money(i.unitPrice * i.quantity)}</span>
                          {ordersOpen && !i.isCancelled && (o.status === 'Pending' || o.status === 'Preparing') && (
                            <button type="button" className="btn btn-ghost btn-small" onClick={() => { setReasonTarget({ kind: 'cancelItem', orderId: o.id, itemId: i.id }); setReason(''); }}>{t.ops.floor.cancelItem}</button>
                          )}
                        </span>
                      </li>
                    ))}
                  </ul>
                </li>
              ))}
            </ul>

            {reasonTarget && (
              <form className="card stack" onSubmit={(e) => { e.preventDefault(); void submitReason(); }}>
                <label className="label" htmlFor="reason">{t.ops.floor.confirmCancelOrder}</label>
                <input id="reason" className="input" value={reason} maxLength={200} autoFocus onChange={(e) => setReason(e.target.value)} placeholder={t.ops.common.reason} />
                <div className="row-gap">
                  <button type="submit" className="btn btn-primary btn-small" disabled={!reason.trim()}>{t.ops.common.save}</button>
                  <button type="button" className="btn btn-ghost btn-small" onClick={() => setReasonTarget(null)}>{t.ops.common.cancel}</button>
                </div>
              </form>
            )}

            {invoice && (
              <>
                <h3>{t.ops.floor.invoice}</h3>
                <div className="card">
                  <div className="row"><span>{t.bill.subtotal}</span><span>{money(invoice.subTotal, invoice.currency)}</span></div>
                  <div className="row"><span>{t.bill.service}</span><span>{money(invoice.serviceFee, invoice.currency)}</span></div>
                  <div className="row"><span>{t.bill.tax}</span><span>{money(invoice.tax, invoice.currency)}</span></div>
                  <div className="row total"><strong>{t.ops.floor.total}</strong><strong>{money(invoice.total, invoice.currency)}</strong></div>
                  <p className="muted small">
                    {t.ops.floor.method}: {invoice.method ? t.ops.labels.methods[invoice.method] : '–'} · {t.ops.floor.status}: {t.ops.labels.payStatus[invoice.status]}
                    {invoice.failureReason ? ` (${invoice.failureReason})` : ''}
                  </p>
                </div>

                <div className="stack">
                  {invoice.method === 'Cash' && invoice.status === 'Unpaid' && (
                    <button type="button" className="btn btn-primary btn-wide" onClick={() => void act(() => ops.confirmCash(tableId), t.ops.common.done)}>
                      {t.ops.floor.confirmCash} · {money(invoice.total, invoice.currency)}
                    </button>
                  )}
                  {invoice.method === 'CliQ' && invoice.status === 'PendingVerification' && (
                    <div className="card stack">
                      <input className="input" value={reference} maxLength={64} placeholder={t.ops.floor.cliqReference} onChange={(e) => setReference(e.target.value)} />
                      <button type="button" className="btn btn-primary btn-wide" onClick={() => void act(() => ops.confirmCliq(tableId, reference.trim()), t.ops.common.done)}>
                        {t.ops.floor.confirmCliq} · {money(invoice.total, invoice.currency)}
                      </button>
                      <button type="button" className="btn btn-secondary btn-wide" onClick={() => { setReasonTarget({ kind: 'rejectCliq' }); setReason(''); }}>{t.ops.floor.rejectCliq}</button>
                    </div>
                  )}
                  {invoice.method === 'Visa' && invoice.status === 'Unpaid' && (
                    <button type="button" className="btn btn-secondary btn-wide" onClick={() => void act(() => ops.cancelVisaAttempt(tableId))}>{t.ops.floor.cancelCard}</button>
                  )}
                </div>
              </>
            )}

            {d.status === 'Closed' && (
              <button type="button" className="btn btn-primary btn-wide" onClick={() => {
                if (window.confirm(t.ops.floor.confirmReset)) void act(async () => { await ops.completeReset(tableId); handleClose(); }, t.ops.common.done);
              }}>
                {t.ops.floor.completeReset}
              </button>
            )}
            {d.status === 'Occupied' && d.orders.every((o) => o.status === 'Cancelled') && (
              <button type="button" className="btn btn-secondary btn-wide" onClick={() => void act(async () => { await ops.abandon(tableId); handleClose(); }, t.ops.common.done)}>
                {t.ops.floor.abandon}
              </button>
            )}
          </>
        )}
      </div>
    </div>
  );
}