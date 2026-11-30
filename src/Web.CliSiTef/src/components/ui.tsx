import type { ReactNode } from 'react';
import { newDocumentNumber } from '../utils/format';

export function Card({ title, actions, children }: { title: string; actions?: ReactNode; children: ReactNode }) {
  return (
    <section className="card">
      <header className="card-header">
        <h2>{title}</h2>
        {actions && <div className="card-actions">{actions}</div>}
      </header>
      <div className="card-body">{children}</div>
    </section>
  );
}

export function Field({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <label className="field">
      <span className="field-label">{label}</span>
      {children}
      {hint && <span className="field-hint">{hint}</span>}
    </label>
  );
}

export function ErrorBox({ message }: { message: string | null | undefined }) {
  return message ? <div className="alert alert-error">{message}</div> : null;
}

export function Badge({ tone, children }: { tone: 'ok' | 'warn' | 'error' | 'info' | 'muted'; children: ReactNode }) {
  return <span className={`badge badge-${tone}`}>{children}</span>;
}

export function DocumentInput({
  value,
  onChange,
  placeholder = 'Gerado automaticamente se vazio'
}: {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
}) {
  return (
    <div className="input-group">
      <input
        value={value}
        inputMode="numeric"
        maxLength={20}
        placeholder={placeholder}
        onChange={(e) => onChange(e.target.value.replace(/\D/g, ''))}
      />
      <button type="button" className="btn btn-light" onClick={() => onChange(newDocumentNumber())}>
        Gerar
      </button>
    </div>
  );
}

export function KeyValue({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="kv">
      {items.map(([key, value]) => (
        <div key={key} className="kv-row">
          <dt>{key}</dt>
          <dd>{value === undefined || value === null || value === '' ? '-' : value}</dd>
        </div>
      ))}
    </dl>
  );
}
