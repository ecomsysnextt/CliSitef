import { useCallback, useState } from 'react';
import { errorMessage } from '../utils/format';

/** Wraps an async UI action with loading and error state. */
export function useAction() {
  const [running, setRunning] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = useCallback(async <T,>(action: () => Promise<T>): Promise<T | undefined> => {
    setRunning(true);
    setError(null);
    try {
      return await action();
    } catch (err) {
      setError(errorMessage(err));
      return undefined;
    } finally {
      setRunning(false);
    }
  }, []);

  return { running, error, setError, run };
}
