import type {
  CancellationRequest,
  DocumentRequest,
  OpenFieldRequest,
  PendingFinalizeRequest,
  PinPadDocumentRequest,
  PinPadStatusResponse,
  ProblemDetails,
  PromptAnswerRequest,
  SaleRequest,
  TefConfigurationResponse,
  TefOperationResponse,
  TefStatusResponse
} from './types';
import { addLogEntry } from './requestLog';

const API_KEY_STORAGE = 'clisitef.apiKey';
const API_KEY_HEADER = 'X-Api-Key';
const SENSITIVE_KEYS = new Set(['value']);

export class ApiError extends Error {
  readonly status: number;
  readonly problem?: ProblemDetails;

  constructor(status: number, problem?: ProblemDetails) {
    super(describeProblem(status, problem));
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
  }
}

function describeProblem(status: number, problem?: ProblemDetails): string {
  if (!problem) return `HTTP ${status}`;
  const validation = problem.errors ? Object.values(problem.errors).flat().join(' ') : '';
  return [problem.title, problem.detail, validation].filter(Boolean).join(' - ') || `HTTP ${status}`;
}

// The key lives only in sessionStorage (cleared when the browser tab is closed).
export function getApiKey(): string {
  return sessionStorage.getItem(API_KEY_STORAGE) ?? '';
}

export function setApiKey(value: string): void {
  if (value) sessionStorage.setItem(API_KEY_STORAGE, value);
  else sessionStorage.removeItem(API_KEY_STORAGE);
}

interface RequestOptions {
  body?: unknown;
  signal?: AbortSignal;
  /** Do not record the call in the request log (used by background polling). */
  silent?: boolean;
  /** Mask the "value" property of the body in the log (passwords typed in prompts). */
  maskBody?: boolean;
}

async function request<T>(method: string, path: string, options: RequestOptions = {}): Promise<T | null> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  const apiKey = getApiKey();
  if (apiKey) headers[API_KEY_HEADER] = apiKey;

  const started = performance.now();
  let status = 0;
  let data: unknown = null;
  try {
    const response = await fetch(path, {
      method,
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: options.signal
    });
    status = response.status;
    const text = await response.text();
    data = text ? safeParse(text) : null;

    if (!response.ok) throw new ApiError(status, (data as ProblemDetails) ?? undefined);
    return data as T | null;
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    if (!(error instanceof ApiError)) {
      data = { error: 'Falha de comunicação com a API. Verifique se o Api.CliSiTef está em execução.' };
      throw new ApiError(0, { title: 'Falha de comunicação com a API', detail: String(error) });
    }
    throw error;
  } finally {
    if (!options.silent) {
      addLogEntry({
        method,
        path,
        status,
        durationMs: Math.round(performance.now() - started),
        requestBody: options.maskBody ? maskSensitive(options.body) : options.body,
        responseBody: data
      });
    }
  }
}

function safeParse(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

function maskSensitive(body: unknown): unknown {
  if (!body || typeof body !== 'object') return body;
  return Object.fromEntries(
    Object.entries(body as Record<string, unknown>).map(([key, value]) =>
      SENSITIVE_KEYS.has(key) && value ? [key, '******'] : [key, value]
    )
  );
}

function required<T>(value: T | null): T {
  if (value === null) throw new ApiError(204, { title: 'Resposta vazia inesperada' });
  return value;
}

const OPS = '/api/tef/operations';

export const tefApi = {
  getStatus: (silent = false) => request<TefStatusResponse>('GET', '/api/tef/status', { silent }).then(required),
  getConfiguration: () => request<TefConfigurationResponse>('GET', '/api/tef/configuration').then(required),
  initialize: () => request<TefStatusResponse>('POST', '/api/tef/initialize').then(required),
  checkPinPad: () => request<PinPadStatusResponse>('GET', '/api/tef/pinpad').then(required),

  startSale: (body: SaleRequest) => request<TefOperationResponse>('POST', `${OPS}/sale`, { body }).then(required),
  startCancellation: (body: CancellationRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/cancellation`, { body }).then(required),
  startAdministrative: (body: DocumentRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/administrative`, { body }).then(required),
  startActivation: () => request<TefOperationResponse>('POST', `${OPS}/activation`).then(required),
  startMobileRecharge: (body: DocumentRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/mobile-recharge`, { body }).then(required),
  startBankingCorrespondent: (body: DocumentRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/banking-correspondent`, { body }).then(required),
  startBankingCorrespondentRecharge: (body: DocumentRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/banking-correspondent-recharge`, { body }).then(required),
  startPendingTransactions: (body: DocumentRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/pending-transactions`, { body }).then(required),
  startOpenField: (body: OpenFieldRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/open-field`, { body }).then(required),
  startPinPadDocument: (body: PinPadDocumentRequest) =>
    request<TefOperationResponse>('POST', `${OPS}/pinpad-document`, { body }).then(required),

  getCurrentOperation: () => request<TefOperationResponse>('GET', `${OPS}/current`, { silent: true }),
  pollOperation: (id: string, knownVersion: number, waitSeconds: number, signal: AbortSignal) =>
    request<TefOperationResponse>(
      'GET',
      `${OPS}/${id}?knownVersion=${knownVersion}&waitSeconds=${waitSeconds}`,
      { signal, silent: true }
    ).then(required),
  answer: (id: string, body: PromptAnswerRequest, masked: boolean) =>
    request<TefOperationResponse>('POST', `${OPS}/${id}/answer`, { body, maskBody: masked }).then(required),
  cancel: (id: string) => request<TefOperationResponse>('POST', `${OPS}/${id}/cancel`).then(required),

  confirmPending: (body: PendingFinalizeRequest) =>
    request<{ message: string }>('POST', '/api/tef/pending/confirm', { body }).then(required),
  undoPending: (body: PendingFinalizeRequest) =>
    request<{ message: string }>('POST', '/api/tef/pending/undo', { body }).then(required)
};
