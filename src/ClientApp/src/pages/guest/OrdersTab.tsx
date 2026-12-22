import { useI18n } from '../../i18n/I18nProvider';
import { formatMoney } from '../../lib/money';
import type { Order } from '../../lib/types';
import { CURRENCY } from './MenuTab';

export function OrdersTab({ orders }: { orders: Order[] }) {
  const { t, lang } = useI18n();
  if (orders.length === 0) return <p className="muted">{t.orders.empty}</p>;

  // Newest first, but keep the original order number.
  const numbered = orders.map((order, index) => ({ order, number: index + 1 })).reverse();

  return (
    <ul className="card-list">
      {numbered.map(({ order, number }) => (
        <li key={order.id} className="card">
          <div className="row">
            <strong>{t.orders.orderNumber(number)}</strong>
            <span className={`chip chip-${order.status}`}>{t.orders.status[order.status]}</span>
          </div>
          <ul className="plain-list">
            {order.items.map((item) => (
              <li key={item.id} className={item.isCancelled ? 'is-cancelled' : ''}>
                <span>
                  {item.quantity} × {item.name}
                  {item.isCancelled && <em> ({t.orders.cancelledItem})</em>}
                </span>
                <span className="muted">{formatMoney(item.unitPrice * item.quantity, CURRENCY, lang)}</span>
                {item.notes && <div className="muted small">“{item.notes}”</div>}
              </li>
            ))}
          </ul>
        </li>
      ))}
    </ul>
  );
}
