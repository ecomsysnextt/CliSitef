const currency = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
const dateTime = new Intl.DateTimeFormat('pt-BR', { dateStyle: 'short', timeStyle: 'medium' });

export function formatCurrency(value: number | undefined | null): string {
  return value === undefined || value === null ? '-' : currency.format(value);
}

export function formatDateTime(value: string | undefined | null): string {
  if (!value) return '-';
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : dateTime.format(date);
}

/** Accepts "10,50", "10.50" and "1.234,56". Returns NaN when invalid. */
export function parseAmount(input: string): number {
  const text = input.trim();
  if (!text) return Number.NaN;
  const normalized = text.includes(',') ? text.replace(/\./g, '').replace(',', '.') : text;
  return /^\d+(\.\d{1,2})?$/.test(normalized) ? Number(normalized) : Number.NaN;
}

/** SiTef date "ddMMyyyy" + time "HHmmss" -> "dd/MM/yyyy HH:mm:ss". */
export function formatSitefDateTime(date?: string, time?: string): string {
  const d = date && date.length >= 8 ? `${date.slice(0, 2)}/${date.slice(2, 4)}/${date.slice(4, 8)}` : date;
  const t = time && time.length >= 6 ? `${time.slice(0, 2)}:${time.slice(2, 4)}:${time.slice(4, 6)}` : time;
  return [d, t].filter(Boolean).join(' ') || '-';
}

/**
 * Pending transaction fiscal date "yyyyMMdd" + time "HHmmss" -> "yyyy-MM-ddTHH:mm:ss"
 * (format expected by PendingFinalizeRequest.fiscalDateTime). Returns undefined when incomplete.
 */
export function toFiscalDateTime(date?: string, time?: string): string | undefined {
  if (!date || date.length < 8) return undefined;
  const t = time && time.length >= 6 ? time : '000000';
  return `${date.slice(0, 4)}-${date.slice(4, 6)}-${date.slice(6, 8)}T${t.slice(0, 2)}:${t.slice(2, 4)}:${t.slice(4, 6)}`;
}

/** Random 6-digit document number (same rule as the API and the WinForms sample). */
export function newDocumentNumber(): string {
  return String(Math.floor(Math.random() * 999_999) + 1).padStart(6, '0');
}

export function isDocumentNumber(value: string): boolean {
  return /^[0-9]{1,20}$/.test(value);
}

export function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
