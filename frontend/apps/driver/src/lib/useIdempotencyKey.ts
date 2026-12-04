import { newIdempotencyKey } from '@tms/api-client';
import { useCallback, useRef } from 'react';

/**
 * One Idempotency-Key per user action: created on the first tap, reused for every retry of that
 * same action, and dropped only after the server confirms. No hidden queue — nothing is sent
 * unless the driver taps.
 */
export function useIdempotencyKey() {
  const ref = useRef<string | null>(null);
  const get = useCallback(() => (ref.current ??= newIdempotencyKey()), []);
  const reset = useCallback(() => {
    ref.current = null;
  }, []);
  const peek = useCallback(() => ref.current, []);
  return { get, reset, peek };
}
