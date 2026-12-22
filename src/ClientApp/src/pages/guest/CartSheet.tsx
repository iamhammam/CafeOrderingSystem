import type { Dispatch } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { cartTotal, MAX_NOTE_LENGTH, type CartAction, type CartLine } from '../../lib/cart';
import { formatMoney } from '../../lib/money';
import { CURRENCY } from './MenuTab';

interface Props {
  cart: CartLine[];
  dispatch: Dispatch<CartAction>;
  busy: boolean;
  canSend: boolean;
  onSend: () => void;
  onClose: () => void;
}

export function CartSheet({ cart, dispatch, busy, canSend, onSend, onClose }: Props) {
  const { t, lang } = useI18n();

  return (
    <div className="sheet-backdrop" role="dialog" aria-modal="true" aria-label={t.menu.cartTitle}>
      <div className="sheet">
        <header className="sheet-header">
          <h2>{t.menu.cartTitle}</h2>
          <button type="button" className="btn btn-ghost btn-small" onClick={onClose}>{t.close}</button>
        </header>

        {cart.length === 0 ? (
          <p className="muted">{t.menu.cartEmpty}</p>
        ) : (
          <ul className="card-list">
            {cart.map((line) => (
              <li key={line.menuItemId} className="card cart-line">
                <div className="cart-line-top">
                  <strong>{line.name}</strong>
                  <span>{formatMoney(line.unitPrice * line.quantity, CURRENCY, lang)}</span>
                </div>
                <div className="cart-line-controls">
                  <div className="stepper">
                    <button type="button" aria-label="-" onClick={() => dispatch({ type: 'decrement', id: line.menuItemId })}>−</button>
                    <span>{line.quantity}</span>
                    <button type="button" aria-label="+" onClick={() => dispatch({ type: 'increment', id: line.menuItemId })}>+</button>
                  </div>
                  <button type="button" className="btn btn-ghost btn-small" onClick={() => dispatch({ type: 'remove', id: line.menuItemId })}>
                    {t.menu.remove}
                  </button>
                </div>
                <input
                  className="input"
                  type="text"
                  value={line.notes}
                  maxLength={MAX_NOTE_LENGTH}
                  placeholder={t.menu.notesPlaceholder}
                  onChange={(e) => dispatch({ type: 'setNotes', id: line.menuItemId, notes: e.target.value })}
                />
              </li>
            ))}
          </ul>
        )}

        <footer className="sheet-footer">
          <div className="row">
            <span>{t.menu.estimate}</span>
            <strong>{formatMoney(cartTotal(cart), CURRENCY, lang)}</strong>
          </div>
          <p className="muted small">{t.menu.estimateNote}</p>
          {!canSend && <p className="notice">{t.menu.paused}</p>}
          <button type="button" className="btn btn-primary btn-wide" disabled={busy || cart.length === 0 || !canSend} onClick={onSend}>
            {busy ? t.menu.sending : t.menu.send}
          </button>
        </footer>
      </div>
    </div>
  );
}
