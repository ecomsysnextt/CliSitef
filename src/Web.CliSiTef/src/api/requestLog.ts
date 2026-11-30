import { useSyncExternalStore } from 'react';

export interface LogEntry {
  id: number;
  timestamp: Date;
  method: string;
  path: string;
  /** 0 = network failure. */
  status: number;
  durationMs: number;
  requestBody?: unknown;
  responseBody?: unknown;
}

const MAX_ENTRIES = 100;
let entries: LogEntry[] = [];
let nextId = 1;
const listeners = new Set<() => void>();

function emit(): void {
  listeners.forEach((listener) => listener());
}

export function addLogEntry(entry: Omit<LogEntry, 'id' | 'timestamp'>): void {
  entries = [{ ...entry, id: nextId++, timestamp: new Date() }, ...entries].slice(0, MAX_ENTRIES);
  emit();
}

export function clearLog(): void {
  entries = [];
  emit();
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function useRequestLog(): LogEntry[] {
  return useSyncExternalStore(subscribe, () => entries);
}
