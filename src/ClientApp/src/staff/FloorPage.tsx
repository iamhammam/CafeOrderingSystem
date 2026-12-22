import { useState, useMemo } from 'react';
import { useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { formatMoney } from '../lib/money';
import { formatAge } from '../lib/time';
import { TableDrawer } from './TableDrawer';
import { useStaff } from './StaffContext';
import { useLive } from './useLive';
import { useNow, useResource } from './useResource';
import type { TableStatus } from '../lib/staffTypes';

/** Waiter / cashier screen: ready orders, guest requests and the live table map with one-tap settlement. */
export function FloorPage() {
  const { t, lang } = useI18n();
  const { ops, user, run, subscribe } = useStaff();
  const tables = useResource(() => ops.floorTables(), [ops]);
  const requests = useResource(() => ops.floorRequests(), [ops]);
  const kitchen = useResource(() => ops.kitchenOrders(), [ops]);
  const reloadAll = async () => { await Promise.all([tables.reload(), requests.reload(), kitchen.reload()]); };
  useLive(subscribe, reloadAll);
  const now = useNow(30_000);
  const [selected, setSelected] = useState<string | null>(null);

  const [filter, setFilter] = useState<'All' | TableStatus>('All');
  const [viewMode, setViewMode] = useState<'Grid' | 'List'>('Grid');
  const [mineOnly, setMineOnly] = useState(false);

  const ready = (kitchen.data ?? []).filter((o) => o.status === 'Ready');
  const visibleTables = (tables.data ?? []).filter((table) => {
    const matchesFilter = filter === 'All' || table.status === filter;
    const matchesMine = !mineOnly || table.assignedStaffId === user.id;
    return matchesFilter && matchesMine;
  });

  const act = async (action: () => Promise<unknown>) => { if (await run(action)) await reloadAll(); };
  const error = tables.error ?? requests.error ?? kitchen.error;

  return (
    <section>
      <div className="row">
        <h1>{t.ops.floor.title}</h1>
        <div className="row-gap">
          <select className="input" value={filter} onChange={(e) => setFilter(e.target.value as 'All' | TableStatus)}>
            <option value="All">{t.ops.common.all}</option>
            <option value="Available">{t.ops.labels.tableStatus.Available}</option>
            <option value="Occupied">{t.ops.labels.tableStatus.Occupied}</option>
            <option value="Billing">{t.ops.labels.tableStatus.Billing}</option>
            <option value="Closed">{t.ops.labels.tableStatus.Closed}</option>
          </select>
          <label className="row-gap small">
            <input type="checkbox" checked={mineOnly} onChange={(e) => setMineOnly(e.target.checked)} /> {t.ops.floor.myTables}
          </label>
          <button type="button" className="btn btn-ghost btn-small" onClick={() => setViewMode(v => v === 'Grid' ? 'List' : 'Grid')}>
            {viewMode === 'Grid' ? 'List' : 'Grid'}
          </button>
        </div>
      </div>
      {error && <p className="notice notice-error">{errorText(t, error)}</p>}

      <div className="two-columns">
        <div>
          <h2>{t.ops.floor.readyToServe} ({ready.length})</h2>
          {ready.length === 0 && <p className="muted">{t.ops.floor.noReady}</p>}
          <ul className="card-list">
            {ready.map((o) => (
              <li key={o.id} className={`card order-card ${o.assignedStaffId === user.id ? 'is-mine' : ''}`}>
                <div className="row">
                  <strong>{t.ops.kitchen.table(o.tableNumber)} {o.assignedStaffId === user.id && <span className="chip chip-Ready">{t.ops.floor.mine}</span>}</strong>
                  <span className="muted small">{o.zone} · {formatAge(now - Date.parse(o.createdAt))}</span>
                </div>
                <ul className="plain-list">{o.items.map((i, index) => <li key={index}>{i.quantity}× {i.name}</li>)}</ul>
                <button type="button" className="btn btn-primary btn-wide" onClick={() => void act(() => ops.serveOrder(o.id))}>{t.ops.floor.serve}</button>
              </li>
            ))}
          </ul>
        </div>

        <div>
          <h2>{t.ops.floor.requests} ({requests.data?.length ?? 0})</h2>
          {(requests.data?.length ?? 0) === 0 && <p className="muted">{t.ops.floor.noRequests}</p>}
          <ul className="card-list">
            {(requests.data ?? []).map((r) => (
              <li key={r.id} className={`card ${r.assignedStaffId === user.id ? 'is-mine' : ''}`}>
                <div className="row">
                  <strong>{t.ops.kitchen.table(r.tableNumber)} · {t.ops.labels.serviceTypes[r.type]}</strong>
                  <span className="muted small">{formatAge(now - Date.parse(r.createdAt))}</span>
                </div>
                {r.note && <p className="note">“{r.note}”</p>}
                <div className="row-gap">
                  {r.status === 'Pending' && <button type="button" className="btn btn-secondary btn-small" onClick={() => void act(() => ops.acknowledgeRequest(r.id))}>{t.ops.floor.acknowledge}</button>}
                  <button type="button" className="btn btn-primary btn-small" onClick={() => void act(() => ops.resolveRequest(r.id))}>{t.ops.floor.resolve}</button>
                </div>
              </li>
            ))}
          </ul>
        </div>
      </div>

      <h2>{t.ops.floor.tables}</h2>
      <div className={viewMode === 'Grid' ? 'table-grid' : 'card-list'}>
        {visibleTables.map((table) => {
            // Determine if table needs attention (Billing status or Unpaid invoice)
            const needsAttention = table.status === 'Billing' ||
              (table.paymentStatus === 'Unpaid' && table.invoiceTotal !== null);

            return (
              <button
                key={table.id}
                type="button"
                className={`table-card status-${table.status} ${table.assignedStaffId === user.id ? 'is-mine' : ''} ${needsAttention ? 'needs-attention' : ''}`}
                onClick={() => setSelected(table.id)}
              >
                <span className="table-number">{table.tableNumber}</span>
                <span className="small">{t.ops.labels.tableStatus[table.status]}</span>
                <span className="muted small">{table.zone}</span>
                {table.invoiceTotal !== null && (
                  <span className="small">
                    {formatMoney(table.invoiceTotal, table.currency ?? 'JOD', lang)}
                    {table.paymentStatus ? ` · ${t.ops.labels.payStatus[table.paymentStatus]}` : ''}
                  </span>
                )}
                <span className="row-gap">
                  {table.readyOrders > 0 && <span className="chip chip-Ready">{t.ops.floor.ready(table.readyOrders)}</span>}
                  {table.openServiceRequests > 0 && <span className="chip chip-Pending">{t.ops.floor.requestCount(table.openServiceRequests)}</span>}
                </span>
              </button>
            );
          })}
      </div>

      {selected && <TableDrawer tableId={selected} onClose={() => setSelected(null)} onChanged={() => void reloadAll()} />}
    </section>
  );
}
