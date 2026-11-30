import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { ApiError, tefApi } from '../api/client';
import { isFinal, type PromptAnswerRequest, type TefOperationResponse, type TefStatusResponse } from '../api/types';

const STATUS_INTERVAL_MS = 5000;
const LONG_POLL_SECONDS = 25;
const RETRY_DELAY_MS = 2000;

interface TefContextValue {
  status: TefStatusResponse | null;
  statusError: string | null;
  refreshStatus: () => Promise<void>;

  /** Operation shown in the monitor (running or last finished). */
  operation: TefOperationResponse | null;
  pollingError: string | null;
  /** Starts an operation. Errors (409 busy, 503 not initialized, 400 validation) are rethrown to the caller. */
  startOperation: (starter: () => Promise<TefOperationResponse>) => Promise<TefOperationResponse>;
  answer: (request: PromptAnswerRequest, masked: boolean) => Promise<void>;
  cancel: () => Promise<void>;
  clearOperation: () => void;
}

const TefContext = createContext<TefContextValue | null>(null);

export function TefProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<TefStatusResponse | null>(null);
  const [statusError, setStatusError] = useState<string | null>(null);
  const [operation, setOperation] = useState<TefOperationResponse | null>(null);
  const [pollingError, setPollingError] = useState<string | null>(null);
  const operationRef = useRef<TefOperationResponse | null>(null);

  // Ignores stale responses: only accept a newer version of the same operation, or a different operation.
  const applyOperation = useCallback((next: TefOperationResponse) => {
    const current = operationRef.current;
    if (current && current.id === next.id && next.version < current.version) return;
    operationRef.current = next;
    setOperation(next);
  }, []);

  const refreshStatus = useCallback(async () => {
    try {
      setStatus(await tefApi.getStatus(true));
      setStatusError(null);
    } catch (error) {
      setStatusError(error instanceof Error ? error.message : String(error));
    }
  }, []);

  // Status polling.
  useEffect(() => {
    void refreshStatus();
    const timer = window.setInterval(() => void refreshStatus(), STATUS_INTERVAL_MS);
    return () => window.clearInterval(timer);
  }, [refreshStatus]);

  // Resumes an operation already running in the API (e.g. after a page reload).
  useEffect(() => {
    tefApi
      .getCurrentOperation()
      .then((current) => {
        if (current && !operationRef.current) applyOperation(current);
      })
      .catch(() => undefined);
  }, [applyOperation]);

  // Long polling of the current operation until it reaches a final status.
  const operationId = operation?.id;
  const operationFinished = operation ? isFinal(operation.status) : true;
  useEffect(() => {
    if (!operationId || operationFinished) return;
    const controller = new AbortController();

    const loop = async () => {
      while (!controller.signal.aborted) {
        const known = operationRef.current?.id === operationId ? operationRef.current.version : 0;
        try {
          const next = await tefApi.pollOperation(operationId, known, LONG_POLL_SECONDS, controller.signal);
          setPollingError(null);
          applyOperation(next);
          if (isFinal(next.status)) {
            void refreshStatus();
            return;
          }
        } catch (error) {
          if (controller.signal.aborted) return;
          if (error instanceof ApiError && error.status === 404) {
            setPollingError('A operação não existe mais na API (a API foi reiniciada?).');
            return;
          }
          setPollingError(error instanceof Error ? error.message : String(error));
          await new Promise((resolve) => setTimeout(resolve, RETRY_DELAY_MS));
        }
      }
    };

    void loop();
    return () => controller.abort();
  }, [operationId, operationFinished, applyOperation, refreshStatus]);

  const startOperation = useCallback(
    async (starter: () => Promise<TefOperationResponse>) => {
      const started = await starter();
      setPollingError(null);
      applyOperation(started);
      void refreshStatus();
      return started;
    },
    [applyOperation, refreshStatus]
  );

  const answer = useCallback(
    async (request: PromptAnswerRequest, masked: boolean) => {
      const current = operationRef.current;
      if (!current) return;
      applyOperation(await tefApi.answer(current.id, request, masked));
    },
    [applyOperation]
  );

  const cancel = useCallback(async () => {
    const current = operationRef.current;
    if (!current) return;
    applyOperation(await tefApi.cancel(current.id));
  }, [applyOperation]);

  const clearOperation = useCallback(() => {
    if (operationRef.current && !isFinal(operationRef.current.status)) return;
    operationRef.current = null;
    setOperation(null);
    setPollingError(null);
  }, []);

  const value = useMemo<TefContextValue>(
    () => ({ status, statusError, refreshStatus, operation, pollingError, startOperation, answer, cancel, clearOperation }),
    [status, statusError, refreshStatus, operation, pollingError, startOperation, answer, cancel, clearOperation]
  );

  return <TefContext.Provider value={value}>{children}</TefContext.Provider>;
}

export function useTef(): TefContextValue {
  const context = useContext(TefContext);
  if (!context) throw new Error('useTef must be used inside TefProvider');
  return context;
}

/** True while an operation is running (start buttons must be disabled). */
export function useTefBusy(): boolean {
  const { operation, status } = useTef();
  return (operation !== null && !isFinal(operation.status)) || status?.busy === true;
}
