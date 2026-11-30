import { clearLog, useRequestLog } from '../api/requestLog';
import { Card } from './ui';

export function RequestLogPanel() {
  const entries = useRequestLog();

  return (
    <Card
      title="Log de requisições"
      actions={
        <button className="btn btn-light btn-sm" onClick={clearLog}>
          Limpar
        </button>
      }
    >
      <p className="muted small">
        Últimas 100 chamadas feitas pela tela (o long polling e o status automático não são registrados). Os dados ficam
        só na memória da página; senhas digitadas em prompts mascarados aparecem como ******.
      </p>
      {entries.length === 0 && <p className="muted">Nenhuma requisição.</p>}
      {entries.map((entry) => (
        <details key={entry.id} className="log-entry">
          <summary>
            <span className={`log-status log-status-${Math.floor(entry.status / 100)}`}>{entry.status || 'ERR'}</span>
            <span className="mono">
              {entry.method} {entry.path}
            </span>
            <span className="muted small">
              {entry.timestamp.toLocaleTimeString('pt-BR')} · {entry.durationMs} ms
            </span>
          </summary>
          {entry.requestBody !== undefined && (
            <>
              <div className="log-label">Requisição</div>
              <pre>{JSON.stringify(entry.requestBody, null, 2)}</pre>
            </>
          )}
          <div className="log-label">Resposta</div>
          <pre>{entry.responseBody === null ? '(vazia)' : JSON.stringify(entry.responseBody, null, 2)}</pre>
        </details>
      ))}
    </Card>
  );
}
