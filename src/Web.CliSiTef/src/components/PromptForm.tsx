import { useEffect, useState, type FormEvent } from 'react';
import type { TefPrompt } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTef } from '../hooks/TefContext';
import { ErrorBox } from './ui';

/** Renders the pending CliSiTef prompt (commands 20, 21, 30, 34) and sends the answer. */
export function PromptForm({ prompt }: { prompt: TefPrompt }) {
  const { answer } = useTef();
  const action = useAction();
  const [value, setValue] = useState('');

  const send = (request: { value?: string; back?: boolean; cancel?: boolean }) =>
    action.run(() => answer({ promptId: prompt.id, ...request }, prompt.masked));

  const submit = (e: FormEvent) => {
    e.preventDefault();
    void send({ value });
  };

  return (
    <div className="prompt">
      <div className="prompt-header">
        <span className="prompt-title">{prompt.title || prompt.message || 'Informe o dado solicitado'}</span>
        <ExpiresIn expiresAt={prompt.expiresAt} />
      </div>
      {prompt.title && prompt.message && prompt.message !== prompt.title && <p className="prompt-message">{prompt.message}</p>}
      <div className="muted small">
        {prompt.type} · comando {prompt.command} · campo {prompt.fieldType}
      </div>

      {prompt.type === 'Confirmation' && (
        <div className="actions">
          <button className="btn btn-success" disabled={action.running} onClick={() => void send({ value: 'true' })}>
            Sim
          </button>
          <button className="btn btn-danger" disabled={action.running} onClick={() => void send({ value: 'false' })}>
            Não
          </button>
        </div>
      )}

      {prompt.type === 'Menu' && (
        <div className="menu-options">
          {prompt.options?.map((option) => (
            <button key={option.code} className="btn btn-light menu-option" disabled={action.running} onClick={() => void send({ value: option.code })}>
              <span className="menu-code">{option.code}</span> {option.text}
            </button>
          ))}
        </div>
      )}

      {(prompt.type === 'Text' || prompt.type === 'Currency') && (
        <form className="input-group" onSubmit={submit}>
          <input
            autoFocus
            type={prompt.masked ? 'password' : 'text'}
            inputMode={prompt.type === 'Currency' ? 'decimal' : undefined}
            autoComplete="off"
            value={value}
            maxLength={prompt.type === 'Text' && prompt.maxLength > 0 ? prompt.maxLength : undefined}
            placeholder={prompt.type === 'Currency' ? 'Ex.: 10,50' : lengthHint(prompt)}
            onChange={(e) => setValue(e.target.value)}
          />
          <button type="submit" className="btn btn-primary" disabled={action.running}>
            Enviar
          </button>
        </form>
      )}

      <div className="actions">
        <button className="btn btn-light btn-sm" disabled={action.running} onClick={() => void send({ back: true })}>
          Voltar
        </button>
        <button className="btn btn-light btn-sm" disabled={action.running} onClick={() => void send({ cancel: true })}>
          Cancelar operação
        </button>
      </div>
      <ErrorBox message={action.error} />
    </div>
  );
}

function lengthHint(prompt: TefPrompt): string {
  if (prompt.maxLength <= 0) return '';
  return prompt.minLength === prompt.maxLength
    ? `${prompt.maxLength} caracteres`
    : `De ${prompt.minLength} a ${prompt.maxLength} caracteres`;
}

function ExpiresIn({ expiresAt }: { expiresAt?: string }) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    if (!expiresAt) return;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [expiresAt]);

  if (!expiresAt) return null;
  const seconds = Math.max(0, Math.round((new Date(expiresAt).getTime() - now) / 1000));
  return <span className={`expires ${seconds <= 30 ? 'expires-soon' : ''}`}>expira em {seconds}s</span>;
}
