import { useEffect, useMemo, useState, type Dispatch } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { guestApi } from '../../lib/api';
import { cartCount, type CartAction, type CartLine } from '../../lib/cart';
import { formatMoney } from '../../lib/money';
import type { MenuItem } from '../../lib/types';

export const CURRENCY = 'JOD';

interface Props {
  cart: CartLine[];
  dispatch: Dispatch<CartAction>;
  orderingOpen: boolean;
  onOpenCart: () => void;
}

export function MenuTab({ cart, dispatch, orderingOpen, onOpenCart }: Props) {
  const { t, lang } = useI18n();
  const [items, setItems] = useState<MenuItem[] | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    let cancelled = false;
    guestApi
      .menu()
      .then((menu) => !cancelled && setItems(menu))
      .catch(() => !cancelled && setFailed(true));
    return () => {
      cancelled = true;
    };
  }, []);

  const groups = useMemo(() => {
    const map = new Map<string, MenuItem[]>();
    for (const item of items ?? []) map.set(item.category, [...(map.get(item.category) ?? []), item]);
    return [...map.entries()];
  }, [items]);

  if (failed) return <p className="notice notice-error">{t.menu.loadFailed}</p>;
  if (!items) return <p className="muted">{t.loading}</p>;

  const count = cartCount(cart);
  const quantityOf = (id: string) => cart.find((l) => l.menuItemId === id)?.quantity ?? 0;

  return (
    <div>
      {!orderingOpen && <p className="notice">{t.menu.paused}</p>}
      {groups.map(([category, list]) => (
        <section key={category} className="menu-group">
          <h2>{category}</h2>
          <ul className="card-list">
            {list.map((item) => {
              const qty = quantityOf(item.id);
              return (
                <li key={item.id} className={`card menu-item ${item.isAvailable ? '' : 'is-unavailable'}`}>
                  <div className="menu-info">
                    <strong>{item.name}</strong>
                    <span className="muted">
                      {formatMoney(item.price, CURRENCY, lang)} · {t.menu.minutes(item.prepTimeMinutes)}
                    </span>
                  </div>
                  {!item.isAvailable ? (
                    <span className="chip chip-Cancelled">{t.menu.unavailable}</span>
                  ) : qty === 0 ? (
                    <button
                      type="button"
                      className="btn btn-primary btn-small"
                      disabled={!orderingOpen}
                      onClick={() => dispatch({ type: 'add', item: { id: item.id, name: item.name, price: item.price } })}
                    >
                      {t.menu.add}
                    </button>
                  ) : (
                    <div className="stepper">
                      <button type="button" aria-label="-" onClick={() => dispatch({ type: 'decrement', id: item.id })}>−</button>
                      <span>{qty}</span>
                      <button type="button" aria-label="+" onClick={() => dispatch({ type: 'increment', id: item.id })}>+</button>
                    </div>
                  )}
                </li>
              );
            })}
          </ul>
        </section>
      ))}

      {count > 0 && (
        <div className="cart-bar">
          <button type="button" className="btn btn-primary btn-wide" onClick={onOpenCart}>
            {t.menu.viewOrder(count)} · {formatMoney(cart.reduce((s, l) => s + l.unitPrice * l.quantity, 0), CURRENCY, lang)}
          </button>
        </div>
      )}
    </div>
  );
}
