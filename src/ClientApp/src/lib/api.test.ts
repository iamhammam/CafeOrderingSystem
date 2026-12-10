import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, guestApi, request, staffApi } from './api';

function respond(status: number, body?: unknown, contentType = 'application/json') {
  return new Response(body === undefined ? null : typeof body === 'string' ? body : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType }
  });
}

function stubFetch(response: Response | Error) {
  const fn = vi.fn(async () => {
    if (response instanceof Error) throw response;
    return response.clone(); // every call gets a fresh, unread body
  });
  vi.stubGlobal('fetch', fn);
  return fn;
}

afterEach(() => vi.unstubAllGlobals());

describe('request', () => {
  it('returns the parsed body and sends the session token and bearer headers', async () => {
    const fetchFn = stubFetch(respond(200, { ok: true }));
    const result = await request<{ ok: boolean }>('/x', { sessionToken: 'tok', bearer: 'jwt' });
    expect(result).toEqual({ ok: true });
    const [url, init] = fetchFn.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe('/x');
    const headers = init.headers as Record<string, string>;
    expect(headers['X-Session-Token']).toBe('tok');
    expect(headers.Authorization).toBe('Bearer jwt');
    expect(init.method).toBe('GET');
  });

  it('posts JSON bodies', async () => {
    const fetchFn = stubFetch(respond(200, {}));
    await request('/x', { body: { a: 1 } });
    const [, init] = fetchFn.mock.calls[0] as unknown as [string, RequestInit];
    expect(init.method).toBe('POST');
    expect(init.body).toBe('{"a":1}');
    expect((init.headers as Record<string, string>)['Content-Type']).toBe('application/json');
  });

  it('returns undefined for 204', async () => {
    stubFetch(respond(204));
    expect(await request('/x', { method: 'POST' })).toBeUndefined();
  });

  it('turns a problem response into an ApiError with the stable code', async () => {
    stubFetch(respond(409, { code: 'table_not_available', title: 'In use', correlationId: 'abc12345' }, 'application/problem+json'));
    await expect(request('/x')).rejects.toMatchObject({ status: 409, code: 'table_not_available', message: 'In use', correlationId: 'abc12345' });
  });

  it('copes with an error that has no JSON body', async () => {
    stubFetch(respond(502, 'Bad gateway', 'text/plain'));
    await expect(request('/x')).rejects.toMatchObject({ status: 502, code: 'error' });
  });

  it('reports network failures as status 0', async () => {
    stubFetch(new TypeError('Failed to fetch'));
    const error = await request('/x').catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 0, code: 'network' });
  });
});

describe('endpoint helpers', () => {
  it('scan posts to the encoded table path without a body', async () => {
    const fetchFn = stubFetch(respond(200, { sessionToken: 't', tableNumber: 1, joinPin: '123456' }));
    await guestApi.scan('ab/cd');
    const [url, init] = fetchFn.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe('/api/public/tables/ab%2Fcd/scan');
    expect(init.method).toBe('POST');
    expect(init.body).toBeUndefined();
  });

  it('join sends the pin and place order sends only ids and quantities', async () => {
    const fetchFn = stubFetch(respond(200, {}));
    await guestApi.join('code', '123456');
    await guestApi.placeOrder('tok', [{ menuItemId: 'a', quantity: 2 }]);
    const calls = fetchFn.mock.calls as unknown as [string, RequestInit][];
    expect(calls[0][1].body).toBe('{"pin":"123456"}');
    expect(calls[1][1].body).toBe('{"lines":[{"menuItemId":"a","quantity":2}]}');
    expect((calls[1][1].headers as Record<string, string>)['X-Session-Token']).toBe('tok');
  });

  it('staff endpoints use the bearer token', async () => {
    const fetchFn = stubFetch(respond(200, []));
    await staffApi.qrTables('jwt-value');
    const [url, init] = fetchFn.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe('/api/manager/tables/qr');
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer jwt-value');
  });
});
