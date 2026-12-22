import { afterEach, describe, expect, it, vi } from 'vitest';
import { opsApi } from './opsApi';

function stub(status = 200, body: unknown = {}) {
  const fn = vi.fn(async () => new Response(status === 204 ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }));
  vi.stubGlobal('fetch', fn);
  return fn;
}

type Call = [string, RequestInit];
const last = (fn: ReturnType<typeof stub>) => fn.mock.calls[fn.mock.calls.length - 1] as unknown as Call;

afterEach(() => vi.unstubAllGlobals());

describe('opsApi', () => {
  it('sends the staff bearer token on every call', async () => {
    const fn = stub(200, []);
    await opsApi('jwt-1').kitchenOrders();
    const [url, init] = last(fn);
    expect(url).toBe('/api/kitchen/orders');
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer jwt-1');
  });

  it('posts actions with a JSON body (empty object when none)', async () => {
    const fn = stub(204);
    await opsApi('t').startOrder('o1');
    let [url, init] = last(fn);
    expect(url).toBe('/api/kitchen/orders/o1/start');
    expect(init.method).toBe('POST');
    expect(init.body).toBe('{}');

    await opsApi('t').confirmCliq('tbl', 'CLQ-1');
    [url, init] = last(fn);
    expect(url).toBe('/api/floor/tables/tbl/confirm-cliq');
    expect(init.body).toBe('{"reference":"CLQ-1"}');

    await opsApi('t').cancelItem('o', 'i', 'Allergy');
    [url, init] = last(fn);
    expect(url).toBe('/api/floor/orders/o/items/i/cancel');
    expect(init.body).toBe('{"reason":"Allergy"}');
  });

  it('builds the analytics query without empty filters', async () => {
    const fn = stub(200, {});
    await opsApi('t').analytics({ from: '2026-12-01', to: '2026-12-07', staffId: '', method: 'Visa', paymentStatus: '', orderStatus: '' });
    expect(last(fn)[0]).toBe('/api/manager/analytics?from=2026-12-01&to=2026-12-07&method=Visa');
  });

  it('builds the audit query and clears staff assignment with null', async () => {
    const fn = stub(200, {});
    await opsApi('t').audit({ action: 'Table.Reset', page: 2, pageSize: 25 });
    expect(last(fn)[0]).toBe('/api/manager/audit?action=Table.Reset&page=2&pageSize=25');

    stub(204);
    const fn2 = stub(204);
    await opsApi('t').assignStaff('table-1', null);
    expect(last(fn2)[1].body).toBe('{"staffId":null}');
  });

  it('creates tables with an optional number', async () => {
    const fn = stub(200, {});
    await opsApi('t').createTable('Garden');
    expect(last(fn)[1].body).toBe('{"zone":"Garden"}');
    await opsApi('t').createTable('Garden', 14);
    expect(last(fn)[1].body).toBe('{"zone":"Garden","number":14}');
  });
});
