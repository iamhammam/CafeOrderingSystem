import { useEffect, useReducer, useState, type ReactNode } from 'react';
import { useParams } from 'react-router-dom';
import { LanguageToggle, useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { guestApi } from '../lib/api';
import { cartReducer, toOrderRequest } from '../lib/cart';
import { loadCart, saveCart } from '../lib/storage';
import type { SessionView } from '../lib/types';
import { BillTab } from './guest/BillTab';
import { CartSheet } from './guest/CartSheet';
import { MenuTab } from './guest/MenuTab';
import { OrdersTab } from './guest/OrdersTab';
import { ServiceBar } from './guest/ServiceBar';
import { useGuestSession } from './guest/useGuestSession';

type Tab = 'menu' | 'orders' | 'bill';

function Centered({ title, children }: { title?: string; children?: ReactNode }) {
  return (
    <main className="page page-centered">
      <div className="topbar topbar-plain"><LanguageToggle /></div>
      <div className="card centered-card">
        {title && <h1>{title}</h1>}
        {children}
      </div>
    </main>
  );
}

export function GuestPage() {
  const { code = '', token = '' } = useParams();
  const { t } = useI18n();

  // Determine if we're on a session URL (/s/:token) or QR URL (/t/:code)
  const isSessionUrl = !!token;
  const tableCode = isSessionUrl ? '' : code;
  const sessionToken = isSessionUrl ? token : '';

  const session = useGuestSession(tableCode, sessionToken);
  const [pin, setPin] = useState('');

  switch (session.phase) {
    case 'loading':
      return <Centered><p className="muted">{t.loading}</p></Centered>;
    case 'invalid':
      return <Centered title={t.states.invalidTitle}><p>{t.states.invalidBody}</p></Centered>;
    case 'ended':
      return (
        <div className="ended-screen" role="status" aria-live="polite">
          <div className="ended-card">
            <svg className="ended-checkmark" viewBox="0 0 100 100" fill="none" xmlns="http://www.w3.org/2000/svg" aria-hidden="true">
              <circle className="ended-checkmark-circle" cx="50" cy="50" r="44" stroke="currentColor" stroke-width="6" stroke-linecap="round"/>
              <path d="M28 52 L46 70 L72 30" stroke="currentColor" stroke-width="6" stroke-linecap="round" stroke-linejoin="round" stroke-dasharray="60" stroke-dashoffset="60"/>
            </svg>
            <h1 className="ended-title">{t.states.endedTitle}</h1>
            <p className="ended-body">{t.states.endedBody}</p>
            <button type="button" className="ended-btn" onClick={session.restart} disabled>
              {t.states.scanAgain}
            </button>
            <p className="ended-hint">{t.states.endedHint}</p>
          </div>
        </div>
      );
    case 'error':
      return (
        <Centered title={t.states.errorTitle}>
          <p>{errorText(t, session.blockingError) || t.states.errorBody}</p>
          <button type="button" className="btn btn-primary btn-wide" onClick={session.restart}>{t.retry}</button>
        </Centered>
      );
    case 'occupied':
      return (
        <Centered title={t.states.occupiedTitle}>
          <p>{t.states.occupiedBody}</p>
          <form
            className="stack"
            onSubmit={(e) => {
              e.preventDefault();
              void session.join(pin);
            }}
          >
            <label className="label" htmlFor="pin">{t.states.pinLabel}</label>
            <input
              id="pin"
              className="input input-pin"
              inputMode="numeric"
              autoComplete="one-time-code"
              pattern="[0-9]{6}"
              maxLength={6}
              value={pin}
              onChange={(e) => setPin(e.target.value.replace(/\D/g, ''))}
            />
            {session.actionError && <p className="notice notice-error">{errorText(t, session.actionError)}</p>}
            <button type="submit" className="btn btn-primary btn-wide" disabled={session.busy || pin.length !== 6}>{t.states.join}</button>
          </form>
        </Centered>
      );
    case 'ready':
      return session.view && session.token ? (
        <Shell session={session} view={session.view} token={session.token} />
      ) : null;
  }
}

function Shell({ session, view, token }: { session: ReturnType<typeof useGuestSession>; view: SessionView; token: string }) {
  const { t } = useI18n();
  const [tab, setTab] = useState<Tab>('menu');
  const [cartOpen, setCartOpen] = useState(false);
  const [toast, setToast] = useState<string | null>(null);
  const [cart, dispatch] = useReducer(cartReducer, token, loadCart);

  useEffect(() => saveCart(token, cart), [token, cart]);
  useEffect(() => {
    if (!toast) return;
    const timer = setTimeout(() => setToast(null), 3500);
    return () => clearTimeout(timer);
  }, [toast]);

  const orderingOpen = view.status === 'Active';
  const paid = view.invoice?.status === 'Paid';

  const sendOrder = async () => {
    const ok = await session.run((tok) => guestApi.placeOrder(tok, toOrderRequest(cart)));
    if (ok) {
      dispatch({ type: 'clear' });
      setCartOpen(false);
      setTab('orders');
      setToast(t.menu.sent);
    }
  };

  const payByCard = async () => {
    await session.run(async (tok) => {
      const intent = await guestApi.startVisa(tok);
      if (!import.meta.env.DEV) window.location.assign(intent.checkoutUrl); // dev: the fake gateway page does not exist
    });
  };

  const simulateCard = async () => {
    await session.run(async (tok) => {
      const intent = await guestApi.startVisa(tok); // idempotent: returns the attempt already in flight
      await guestApi.simulateVisa(intent.reference);
    });
  };

  const changeTab = (next: Tab) => {
    session.dismissError();
    setTab(next);
  };

  return (
    <main className="page">
      <header className="topbar">
        <div>
          <strong>{t.table(view.tableNumber)}</strong>
          <div className="muted small">{t.sharePin} <span className="mono">{view.joinPin}</span></div>
        </div>
        <LanguageToggle />
      </header>

      {!paid && (
        <ServiceBar
          requests={view.serviceRequests}
          busy={session.busy}
          onRequest={(type) => void session.run((tok) => guestApi.requestService(tok, type))}
        />
      )}

      {session.actionError && (
        <p className="notice notice-error" role="alert">
          {errorText(t, session.actionError)}{' '}
          <button type="button" className="btn btn-ghost btn-small" onClick={session.dismissError}>{t.close}</button>
        </p>
      )}
      {toast && <p className="notice notice-success" role="status">{toast}</p>}

      <div className="content">
        {tab === 'menu' && (
          <MenuTab cart={cart} dispatch={dispatch} orderingOpen={orderingOpen} onOpenCart={() => setCartOpen(true)} />
        )}
        {tab === 'orders' && <OrdersTab orders={view.orders} />}
        {tab === 'bill' && (
          <BillTab
            view={view}
            busy={session.busy}
            onRequestBill={() => void session.run((tok) => guestApi.bill(tok))}
            onReopen={() => void session.run((tok) => guestApi.reopen(tok)).then((ok) => ok && setTab('menu'))}
            onChoose={(method) => void session.run((tok) => guestApi.chooseMethod(tok, method))}
            onPayByCard={() => void payByCard()}
            onSimulateCard={() => void simulateCard()}
          />
        )}
      </div>

      <nav className="tabbar" aria-label="Sections">
        {(['menu', 'orders', 'bill'] as const).map((id) => (
          <button key={id} type="button" className={`tab ${tab === id ? 'is-active' : ''}`} onClick={() => changeTab(id)}>
            {t.tabs[id]}
          </button>
        ))}
      </nav>

      {cartOpen && (
        <CartSheet
          cart={cart}
          dispatch={dispatch}
          busy={session.busy}
          canSend={orderingOpen}
          onSend={() => void sendOrder()}
          onClose={() => setCartOpen(false)}
        />
      )}
    </main>
  );
}
