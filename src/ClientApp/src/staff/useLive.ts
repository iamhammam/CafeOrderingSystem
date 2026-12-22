import { useEffect, useRef } from 'react';
import type { Subscriber } from './StaffContext';

/** Calls `refresh` (debounced) whenever the server pushes any event. */
export function useLive(subscribe: (listener: Subscriber) => () => void, refresh: () => void | Promise<void>, delayMs = 250): void {
  const latest = useRef(refresh);
  latest.current = refresh;

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const unsubscribe = subscribe(() => {
      if (timer) clearTimeout(timer);
      timer = setTimeout(() => void latest.current(), delayMs);
    });
    return () => {
      unsubscribe();
      if (timer) clearTimeout(timer);
    };
  }, [subscribe, delayMs]);
}
