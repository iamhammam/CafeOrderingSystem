import { useState } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { formatMoney } from '../../lib/money';
import type { PaymentMethod, SessionView } from '../../lib/types';

interface Props {
  view: SessionView;
  busy: boolean;
  onRequestBill: () => void;
  onReopen: () => void;
  onChoose: (method: Exclude<PaymentMethod, 'Visa'>) => void;
  onPayByCard: () => void;
  onSimulateCard: () => void;
}

function CopyRow({ label, value }: { label: string; value: string }) {
  const { t } = useI18n();
  const [copied, setCopied] = useState(false);
  return (
    <div className="copy-row">
      <div>
        <span className="muted small">{label}</span>
        <div className="mono">{value || '—'}</div>
      </div>
      {value && (
        <button
          type="button"
          className="btn btn-ghost btn-small"
          onClick={() => {
            void navigator.clipboard?.writeText(value).then(() => {
              setCopied(true);
              setTimeout(() => setCopied(false), 1500);
            });
          }}
        >
          {copied ? t.bill.copied : t.bill.copy}
        </button>
      )}
    </div>
  );
}

export function BillTab({ view, busy, onRequestBill, onReopen, onChoose, onPayByCard, onSimulateCard }: Props) {
  const { t, lang } = useI18n();
  const invoice = view.invoice;
  const hasBillableOrders = view.orders.some((o) => o.status !== 'Cancelled' && o.items.some((i) => !i.isCancelled));

  if (!invoice) {
    return hasBillableOrders ? (
      <button type="button" className="btn btn-primary btn-wide" disabled={busy} onClick={onRequestBill}>
        {t.bill.request}
      </button>
    ) : (
      <p className="muted">{t.bill.nothingYet}</p>
    );
  }

  const money = (value: number) => formatMoney(value, invoice.currency, lang);
  const paid = invoice.status === 'Paid';
  const waitingCliq = invoice.status === 'PendingVerification' && invoice.method === 'CliQ';
  const cardInProgress = invoice.method === 'Visa' && invoice.status === 'Unpaid';
  const cashChosen = invoice.method === 'Cash' && invoice.status === 'Unpaid';

  return (
    <div className="stack">
      <section className="card">
        <div className="row"><span>{t.bill.subtotal}</span><span>{money(invoice.subTotal)}</span></div>
        <div className="row"><span>{t.bill.service}</span><span>{money(invoice.serviceFee)}</span></div>
        <div className="row"><span>{t.bill.tax}</span><span>{money(invoice.tax)}</span></div>
        <div className="row total"><strong>{t.bill.total}</strong><strong>{money(invoice.total)}</strong></div>
      </section>

      {paid && (
        <section className="card card-success">
          <h2>{t.bill.paidTitle}</h2>
          <p>{t.bill.paidBody}</p>
        </section>
      )}

      {invoice.status === 'Failed' && (
        <p className="notice notice-error">
          {t.bill.failed} {invoice.failureReason ? t.bill.failedReason(invoice.failureReason) : ''}
        </p>
      )}

      {waitingCliq && view.cliQ && (
        <section className="card">
          <h2>{t.bill.cliqTitle}</h2>
          <CopyRow label={t.bill.alias} value={view.cliQ.alias} />
          <CopyRow label={t.bill.iban} value={view.cliQ.iban} />
          <CopyRow label={t.bill.accountName} value={view.cliQ.accountName} />
          <CopyRow label={t.bill.amount} value={money(view.cliQ.amount)} />
          <CopyRow label={t.bill.reference} value={view.cliQ.reference} />
          <p className="notice">{t.bill.cliqWaiting}</p>
        </section>
      )}

      {cashChosen && <p className="notice">{t.bill.cashNotice}</p>}

      {cardInProgress && (
        <section className="card">
          <p>{t.bill.cardNotice}</p>
          <button type="button" className="btn btn-primary btn-wide" disabled={busy} onClick={onPayByCard}>
            {t.bill.payByCard}
          </button>
          {import.meta.env.DEV && (
            <button type="button" className="btn btn-ghost btn-wide" disabled={busy} onClick={onSimulateCard}>
              {t.bill.devSimulate}
            </button>
          )}
        </section>
      )}

      {!paid && !waitingCliq && (
        <section className="card">
          <h2>{t.bill.choose}</h2>
          <div className="stack">
            <button type="button" className="btn btn-secondary btn-wide" disabled={busy} onClick={() => onChoose('Cash')}>{t.bill.cash}</button>
            <button type="button" className="btn btn-secondary btn-wide" disabled={busy} onClick={() => onChoose('CliQ')}>{t.bill.cliq}</button>
            <button type="button" className="btn btn-secondary btn-wide" disabled={busy} onClick={onPayByCard}>{t.bill.visa}</button>
          </div>
          <button type="button" className="btn btn-ghost btn-wide" disabled={busy} onClick={onReopen}>{t.bill.addMore}</button>
        </section>
      )}
    </div>
  );
}
