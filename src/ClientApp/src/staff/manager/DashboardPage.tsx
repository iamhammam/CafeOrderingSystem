import { useMemo, useState } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { errorText } from '../../i18n/strings';
import { barPercent, maxOf } from '../../lib/bars';
import { formatMoney } from '../../lib/money';
import type { AnalyticsFilters } from '../../lib/staffTypes';
import { addDays, dateInputValue, formatDuration } from '../../lib/time';
import { useStaff } from '../StaffContext';
import { useResource } from '../useResource';

const today = () => dateInputValue(new Date());

function Kpi({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div className="card kpi">
      <span className="muted small">{label}</span>
      <strong className="kpi-value">{value}</strong>
      {hint && <span className="muted small">{hint}</span>}
    </div>
  );
}

/** Manager overview: revenue, payment methods, best sellers, speed of service and staff accountability. */
export function DashboardPage() {
  const { t, lang } = useI18n();
  const { ops } = useStaff();
  const [draft, setDraft] = useState<AnalyticsFilters>({ from: today(), to: today(), staffId: '', method: '', paymentStatus: '', orderStatus: '' });
  const [applied, setApplied] = useState(draft);
  const users = useResource(() => ops.users(), [ops]);
  const result = useResource(() => ops.analytics(applied), [ops, applied]);

  const report = result.data?.report;
  const money = (v: number) => formatMoney(v, 'JOD', lang);
  const maxMethod = useMemo(() => maxOf((report?.revenue.byMethod ?? []).map((m) => m.total)), [report]);
  const maxDay = useMemo(() => maxOf((report?.daily ?? []).map((d) => d.total)), [report]);
  const maxItem = useMemo(() => maxOf((report?.topItems ?? []).map((i) => i.quantity)), [report]);
  const set = <K extends keyof AnalyticsFilters>(key: K, value: AnalyticsFilters[K]) => setDraft((d) => ({ ...d, [key]: value }));
  const preset = (days: number) => {
    const next = { ...draft, from: addDays(today(), -(days - 1)), to: today() };
    setDraft(next);
    setApplied(next);
  };

  return (
    <section>
      <h1>{t.ops.dashboard.title}</h1>

      <form className="card filters" onSubmit={(e) => { e.preventDefault(); setApplied(draft); }}>
        <label>{t.ops.common.from}<input className="input" type="date" value={draft.from} max={draft.to} onChange={(e) => set('from', e.target.value)} /></label>
        <label>{t.ops.common.to}<input className="input" type="date" value={draft.to} min={draft.from} onChange={(e) => set('to', e.target.value)} /></label>
        <label>{t.ops.dashboard.staffFilter}
          <select className="input" value={draft.staffId} onChange={(e) => set('staffId', e.target.value)}>
            <option value="">{t.ops.common.all}</option>
            {(users.data ?? []).filter((u) => u.role !== 'Manager').map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
          </select>
        </label>
        <label>{t.ops.dashboard.method}
          <select className="input" value={draft.method} onChange={(e) => set('method', e.target.value as AnalyticsFilters['method'])}>
            <option value="">{t.ops.common.all}</option>
            {(['Cash', 'Visa', 'CliQ'] as const).map((m) => <option key={m} value={m}>{t.ops.labels.methods[m]}</option>)}
          </select>
        </label>
        <label>{t.ops.dashboard.paymentStatus}
          <select className="input" value={draft.paymentStatus} onChange={(e) => set('paymentStatus', e.target.value as AnalyticsFilters['paymentStatus'])}>
            <option value="">{t.ops.common.all}</option>
            {(['Paid', 'Unpaid', 'PendingVerification', 'Failed'] as const).map((s) => <option key={s} value={s}>{t.ops.labels.payStatus[s]}</option>)}
          </select>
        </label>
        <label>{t.ops.dashboard.orderStatus}
          <select className="input" value={draft.orderStatus} onChange={(e) => set('orderStatus', e.target.value as AnalyticsFilters['orderStatus'])}>
            <option value="">{t.ops.common.all}</option>
            {(['Pending', 'Preparing', 'Ready', 'Served', 'Cancelled'] as const).map((s) => <option key={s} value={s}>{t.orders.status[s]}</option>)}
          </select>
        </label>
        <div className="row-gap">
          <button type="submit" className="btn btn-primary btn-small">{t.ops.common.apply}</button>
          <button type="button" className="btn btn-ghost btn-small" onClick={() => preset(1)}>{t.ops.dashboard.today}</button>
          <button type="button" className="btn btn-ghost btn-small" onClick={() => preset(7)}>{t.ops.dashboard.last7}</button>
        </div>
      </form>

      {result.error && <p className="notice notice-error">{errorText(t, result.error)}</p>}
      {result.loading && !report && <p className="muted">{t.loading}</p>}

      {report && (
        <>
          <div className="kpi-grid">
            <Kpi label={t.ops.dashboard.revenue} value={money(report.revenue.total)} />
            <Kpi label={t.ops.dashboard.paidInvoices} value={String(report.revenue.paidCount)} />
            <Kpi label={t.ops.dashboard.averageTicket} value={money(report.revenue.averageTicket)} />
            <Kpi label={t.ops.dashboard.orders} value={`${report.orders.served} / ${report.orders.cancelled}`} hint={`${t.orders.status.Served} / ${t.orders.status.Cancelled}`} />
            <Kpi label={t.ops.dashboard.delayed} value={String(report.timing.delayedCount)} />
          </div>

          <div className="two-columns">
            <section className="card">
              <h2>{t.ops.dashboard.byMethod}</h2>
              {report.revenue.byMethod.map((m) => (
                <div key={m.method} className="bar-row">
                  <span>{t.ops.labels.methods[m.method]} <span className="muted small">({m.count})</span></span>
                  <div className="bar"><div className="bar-fill" style={{ width: `${barPercent(m.total, maxMethod)}%` }} /></div>
                  <strong>{money(m.total)}</strong>
                </div>
              ))}
              <h3>{t.ops.dashboard.byStatus}</h3>
              <ul className="plain-list">
                {report.revenue.byStatus.map((s) => (
                  <li key={s.status}><span>{t.ops.labels.payStatus[s.status]} ({s.count})</span><span>{money(s.total)}</span></li>
                ))}
              </ul>
            </section>

            <section className="card">
              <h2>{t.ops.dashboard.timing}</h2>
              <ul className="plain-list">
                <li><span>{t.ops.dashboard.avgPrep}</span><strong>{formatDuration(report.timing.averagePrepSeconds)}</strong></li>
                <li><span>{t.ops.dashboard.avgDelay}</span><strong>{formatDuration(report.timing.averageServiceDelaySeconds)}</strong></li>
                <li><span>{t.ops.dashboard.avgTotal}</span><strong>{formatDuration(report.timing.averageTotalSeconds)}</strong></li>
                <li><span>{t.ops.dashboard.delayed}</span><strong>{report.timing.delayedCount}</strong></li>
              </ul>
              <p className="muted small">{t.ops.dashboard.note(result.data!.serviceDelayThresholdMinutes)}</p>
            </section>
          </div>

          <section className="card">
            <h2>{t.ops.dashboard.daily}</h2>
            <div className="chart" role="img" aria-label={t.ops.dashboard.daily}>
              {report.daily.map((d) => (
                <div key={d.date} className="chart-col" title={`${d.date}: ${money(d.total)} (${d.count})`}>
                  <div className="chart-bar" style={{ height: `${barPercent(d.total, maxDay)}%` }} />
                  <span className="chart-label">{d.date.slice(5)}</span>
                </div>
              ))}
            </div>
          </section>

          <div className="two-columns">
            <section className="card">
              <h2>{t.ops.dashboard.topItems}</h2>
              {report.topItems.length === 0 && <p className="muted">{t.ops.common.empty}</p>}
              {report.topItems.map((i) => (
                <div key={i.name} className="bar-row">
                  <span>{i.name}</span>
                  <div className="bar"><div className="bar-fill" style={{ width: `${barPercent(i.quantity, maxItem)}%` }} /></div>
                  <strong>{i.quantity}</strong>
                </div>
              ))}
            </section>
            <section className="card">
              <h2>{t.ops.dashboard.orders}</h2>
              <ul className="plain-list">
                {(['pending', 'preparing', 'ready', 'served', 'cancelled'] as const).map((key) => (
                  <li key={key}><span>{t.orders.status[(key.charAt(0).toUpperCase() + key.slice(1)) as 'Pending']}</span><strong>{report.orders[key]}</strong></li>
                ))}
              </ul>
            </section>
          </div>

          <section className="card table-scroll">
            <h2>{t.ops.dashboard.staff}</h2>
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t.ops.common.name}</th><th>{t.ops.users.role}</th><th>{t.ops.dashboard.ordersPrepared}</th>
                  <th>{t.ops.dashboard.avgPrep}</th><th>{t.ops.dashboard.ordersServed}</th><th>{t.ops.dashboard.avgDelay}</th>
                  <th>{t.ops.dashboard.delayed}</th><th>{t.ops.dashboard.confirmed}</th><th>{t.ops.dashboard.tablesHandled}</th>
                </tr>
              </thead>
              <tbody>
                {report.staff.map((s) => (
                  <tr key={s.userId}>
                    <td>{s.name}</td>
                    <td>{t.ops.labels.roles[s.role]}</td>
                    <td>{s.ordersPrepared}</td>
                    <td>{formatDuration(s.averagePrepSeconds)}</td>
                    <td>{s.ordersServed}</td>
                    <td>{formatDuration(s.averageServiceDelaySeconds)}</td>
                    <td className={s.delayedServices > 0 ? 'text-danger' : ''}>{s.delayedServices}</td>
                    <td>{s.paymentsConfirmed} · {money(s.amountConfirmed)}</td>
                    <td>{s.tablesHandled.join(', ') || '–'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        </>
      )}
    </section>
  );
}
