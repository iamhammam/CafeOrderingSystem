import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

/** Events the server pushes to a guest (only for that guest's own session). */
export const GUEST_EVENTS = ['orderUpdated', 'invoiceUpdated', 'serviceRequestUpdated', 'sessionEnded'] as const;

export interface GuestHub {
  stop: () => Promise<void>;
}

const sleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms));

/**
 * Connects the guest to the live channel. It keeps retrying until the first connection works, then relies on SignalR's
 * automatic reconnect; `onReconnected` lets the page re-sync after a gap. The server refuses unknown/expired sessions.
 */
export function connectGuestHub(
  token: string,
  onEvent: (name: string) => void,
  onReconnected: () => void
): GuestHub {
  const connection = new HubConnectionBuilder()
    .withUrl(`/hubs/cafe?sessionToken=${encodeURIComponent(token)}`)
    .withAutomaticReconnect([0, 2000, 5000, 10000, 20000])
    .configureLogging(LogLevel.Warning)
    .build();

  for (const name of GUEST_EVENTS) connection.on(name, () => onEvent(name));
  connection.onreconnected(() => onReconnected());

  let stopped = false;
  void (async () => {
    while (!stopped) {
      try {
        await connection.start();
        return;
      } catch {
        await sleep(3000);
      }
    }
  })();

  return {
    stop: async () => {
      stopped = true;
      try {
        await connection.stop();
      } catch {
        // already stopped
      }
    }
  };
}
