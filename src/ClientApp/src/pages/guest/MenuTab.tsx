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
  const [revealedCategories, setRevealedCategories] = useState<Set<string>>(new Set());

  useEffect(() => {
    let cancelled = false;
    guestApi
      .menu()
      .then((menu) => {
        if (!cancelled) {
          setItems(menu);
          // Stagger reveal of categories
          const cats = Array.from(new Set(menu.map((m) => m.category)));
          cats.forEach((cat, i) => setTimeout(() => setRevealedCategories((s) => new Set(s).add(cat)), i * 80));
        }
      })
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
    <div className="menu-tabs">
      {!orderingOpen && <p className="notice" style={{ animation: 'slideIn var(--duration-normal) var(--ease-out-cubic)' }}>{t.menu.paused}</p>}
      {groups.map(([category, list], catIdx) => (
        <section
          key={category}
          className="menu-group"
          style={{
            opacity: revealedCategories.has(category) ? 1 : 0,
            transform: revealedCategories.has(category) ? 'translateY(0)' : 'translateY(12px)',
            transition: `opacity var(--duration-normal) var(--ease-out-cubic) ${catIdx * 80}ms, transform var(--duration-normal) var(--ease-out-cubic) ${catIdx * 80}ms`,
          }}
        >
          <h2 style={{ marginBottom: '0.5rem', color: 'var(--muted)', fontSize: '0.8rem', textTransform: 'uppercase', letterSpacing: '0.08em', fontWeight: 700 }}>
            {category}
          </h2>
          <ul className="card-list">
            {list.map((item, itemIdx) => {
              const qty = quantityOf(item.id);
              return (
                <li
                  key={item.id}
                  className={`card menu-item ${item.isAvailable ? '' : 'is-unavailable'}`}
                  style={{
                    opacity: revealedCategories.has(category) ? 1 : 0,
                    transform: revealedCategories.has(category) ? 'translateX(0)' : 'translateX(-16px)',
                    transition: `opacity var(--duration-fast) var(--ease-out-cubic) ${catIdx * 80 + itemIdx * 30}ms, transform var(--duration-fast) var(--ease-out-cubic) ${catIdx * 80 + itemIdx * 30}ms`,
                  }}
                >
                  <div className="menu-info">
                    {item.imageUrl ? <img src={item.imageUrl} alt={item.name} className="menu-item-thumb" /> : null}
                    <strong>{item.name}</strong>
                    <span className="muted small">
                      {formatMoney(item.price, CURRENCY, lang)} · {t.menu.minutes(item.prepTimeMinutes)}
                    </span>
                  </div>
                  {!item.isAvailable ? (
                    <span className="chip chip-Cancelled" style={{ transition: 'opacity var(--duration-fast) var(--ease-out-cubic)' }}>{t.menu.unavailable}</span>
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
        <div className="cart-bar" style={{ animation: 'slideUp var(--duration-normal) var(--ease-out-cubic) 0.2s both' }}>
          <button type="button" className="btn btn-primary btn-wide" onClick={onOpenCart}>
            {t.menu.viewOrder(count)} · {formatMoney(cart.reduce((s, l) => s + l.unitPrice * l.quantity, 0), CURRENCY, lang)}
          </button>
        </div>
      )}
    </div>
  );
}
