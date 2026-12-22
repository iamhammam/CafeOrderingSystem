import { useMemo, useState, type ReactNode } from 'react';
import { useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { formatAge } from '../lib/time';
import type { KitchenOrder } from '../lib/staffTypes';
import { useStaff } from './StaffContext';
import { useLive } from './useLive';
import { useNow, useResource } from './useResource';

const LATE_AFTER_MS = 10 * 60_000;

function OrderCard({ order, now, children }: { order: KitchenOrder; now: number; children: ReactNode }) {
  const { t } = useI18n();
  const age = now - Date.parse(order.createdAt);
  return (
    <li className={`card order-card ${age > LATE_AFTER_MS && order.status !== 'Ready' ? 'is-late' : ''}`}>
      <div className="row">
        <strong>{t.ops.kitchen.table(order.tableNumber)}</strong>
        <span className="muted small">{order.zone} · {formatAge(age)}</span>
      </div>
      <ul className="plain-list">
        {order.items.map((item, index) => (
          <li key={index}>
            <span><strong>{item.quantity}×</strong> {item.name}</span>
            {item.notes && <span className="note">“{item.notes}”</span>}
          </li>
        ))}
      </ul>
      {children}
    </li>
  );
}

function StockPanel({ onClose }: { onClose: () => void }) {
  const { t } = useI18n();
  const { ops, run } = useStaff();
  const menu = useResource(() => ops.kitchenMenu(), [ops]);
  const [filter, setFilter] = useState('');

  const items = useMemo(
    () => (menu.data ?? []).filter((m) => m.name.toLowerCase().includes(filter.trim().toLowerCase())),
    [menu.data, filter]
  );

  return (
    <div className="sheet-backdrop" role="dialog" aria-modal="true" aria-label={t.ops.kitchen.stockTitle}>
      <div className="sheet">
        <header className="sheet-header">
          <h2>{t.ops.kitchen.stockTitle}</h2>
          <button type="button" className="btn btn-ghost btn-small" onClick={onClose}>{t.close}</button>
        </header>
        <input className="input" type="search" placeholder={t.ops.common.search} value={filter} onChange={(e) => setFilter(e.target.value)} />
        <ul className="card-list">
          {items.map((item) => (
            <li key={item.id} className="card menu-item">
              <div className="menu-info">
                <strong>{item.name}</strong>
                <span className="muted small">{item.category}</span>
              </div>
              <button
                type="button"
                className={`btn btn-small ${item.isAvailable ? 'btn-secondary' : 'btn-done'}`}
                onClick={async () => {
                  if (await run(() => ops.setAvailabilityFromKitchen(item.id, !item.isAvailable))) await menu.reload();
                }}
              >
                {item.isAvailable ? t.ops.kitchen.available : t.ops.kitchen.soldOut}
              </button>
            </li>
          ))}
        </ul>
      </div>
    </div>
  );
}

/** Barista screen: new orders -> preparing -> ready. Updates instantly when a guest orders. */
export function KitchenPage() {
  const { t } = useI18n();
  const { ops, user, run, subscribe } = useStaff();
  const orders = useResource(() => ops.kitchenOrders(), [ops]);
  useLive(subscribe, orders.reload);
  const now = useNow(15_000);
  const [stockOpen, setStockOpen] = useState(false);

  const canPrepare = user.role === 'Barista' || user.role === 'Manager';
  const canServe = user.role === 'Staff' || user.role === 'Manager';
  const act = async (action: () => Promise<unknown>) => {
    if (await run(action)) await orders.reload();
  };

  const by = (status: KitchenOrder['status']) => (orders.data ?? []).filter((o) => o.status === status);

  return (
    <section>
      <div className="row">
        <h1>{t.ops.kitchen.title}</h1>
        <button type="button" className="btn btn-secondary btn-small" onClick={() => setStockOpen(true)}>{t.ops.kitchen.outOfStock}</button>
      </div>
      {orders.error && <p className="notice notice-error">{errorText(t, orders.error)}</p>}
      {orders.data && orders.data.length === 0 && <p className="muted">{t.ops.kitchen.empty}</p>}

      <div className="kanban">
        <div>
          <h2>{t.ops.kitchen.pending} ({by('Pending').length})</h2>
          <ul className="card-list">
            {by('Pending').map((o) => (
              <OrderCard key={o.id} order={o} now={now}>
                {canPrepare && <button type="button" className="btn btn-primary btn-wide" onClick={() => void act(() => ops.startOrder(o.id))}>{t.ops.kitchen.start}</button>}
              </OrderCard>
            ))}
          </ul>
        </div>
        <div>
          <h2>{t.ops.kitchen.preparing} ({by('Preparing').length})</h2>
          <ul className="card-list">
            {by('Preparing').map((o) => (
              <OrderCard key={o.id} order={o} now={now}>
                {canPrepare && <button type="button" className="btn btn-primary btn-wide" onClick={() => void act(() => ops.readyOrder(o.id))}>{t.ops.kitchen.markReady}</button>}
              </OrderCard>
            ))}
          </ul>
        </div>
        <div>
          <h2>{t.ops.kitchen.ready} ({by('Ready').length})</h2>
          <ul className="card-list">
            {by('Ready').map((o) => (
              <OrderCard key={o.id} order={o} now={now}>
                {canServe
                  ? <button type="button" className="btn btn-secondary btn-wide" onClick={() => void act(() => ops.serveOrder(o.id))}>{t.ops.kitchen.serve}</button>
                  : <p className="muted small">{t.ops.kitchen.waitingServe}</p>}
              </OrderCard>
            ))}
          </ul>
        </div>
      </div>
      {stockOpen && <StockPanel onClose={() => setStockOpen(false)} />}
    </section>
  );
}
