import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { useEffect, useRef, useState } from 'react';

export type HubStatus = 'connecting' | 'connected' | 'reconnecting' | 'offline';

/** Everything the server pushes to staff (docs/api.md). Which ones arrive depends on the role's groups. */
export const STAFF_EVENTS = [
  'orderPlaced', 'orderUpdated', 'orderReady', 'orderServed', 'serviceRequested', 'serviceRequestUpdated',
  'billRequested', 'billReopened', 'cashPaymentRequested', 'cliqAwaitingVerification', 'tablePaid', 'paymentFailed',
  'tableStatusChanged', 'sessionStarted', 'tableReset'
] as const;

export type StaffEventHandler = (name: string, payload: Record<string, unknown>) => void;

const sleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms));

/** Live channel for a signed-in staff member. No polling: the screens refresh when the server says something changed. */
export function useStaffHub(token: string, onEvent: StaffEventHandler): HubStatus {
  const [status, setStatus] = useState<HubStatus>('connecting');
  const handler = useRef(onEvent);
  handler.current = onEvent;

  useEffect(() => {
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/cafe', { accessTokenFactory: () => token })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 20000])
      .configureLogging(LogLevel.Warning)
      .build();

    for (const name of STAFF_EVENTS) {
      connection.on(name, (payload: unknown) => {
        const body = payload && typeof payload === 'object' ? (payload as Record<string, unknown>) : {};
        handler.current(name, body);
      });
    }
    connection.onreconnecting(() => setStatus('reconnecting'));
    connection.onreconnected(() => {
      setStatus('connected');
      handler.current('reconnected', {}); // we may have missed events: ask the screens to re-read
    });
    connection.onclose(() => setStatus('offline'));

    let stopped = false;
    void (async () => {
      while (!stopped) {
        try {
          setStatus('connecting');
          await connection.start();
          if (!stopped) setStatus('connected');
          return;
        } catch {
          setStatus('offline');
          await sleep(3000);
        }
      }
    })();

    return () => {
      stopped = true;
      void connection.stop();
    };
  }, [token]);

  return status;
}
