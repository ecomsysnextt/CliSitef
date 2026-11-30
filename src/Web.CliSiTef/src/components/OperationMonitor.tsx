import { QRCodeSVG } from 'qrcode.react';
import { isFinal, type OperationStatus, type OperationType } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTef } from '../hooks/TefContext';
import { formatDateTime } from '../utils/format';
import { PromptForm } from './PromptForm';
import { ResultView } from './ResultView';
import { Badge, Card, ErrorBox } from './ui';

const TYPE_LABELS: Record<OperationType, string> = {
  Sale: 'Venda',
  Cancellation: 'Cancelamento',
  Administrative: 'Administrativo',
  Activation: 'Teste de ativação',
  MobileRecharge: 'Recarga de celular',
  BankingCorrespondent: 'Correspondente bancário',
  BankingCorrespondentRecharge: 'Recarga via correspondente',
  PendingTransactions: 'Transações pendentes',
  OpenField: 'Campo aberto no pinpad',
  PinPadDocument: 'CPF/CNPJ no pinpad'
};

const STATUS_BADGES: Record<OperationStatus, { tone: 'ok' | 'warn' | 'error' | 'info' | 'muted'; label: string }> = {
  Queued: { tone: 'muted', label: 'Na fila' },
  Running: { tone: 'info', label: 'Em andamento' },
  WaitingInput: { tone: 'warn', label: 'Aguardando resposta' },
  Completed: { tone: 'ok', label: 'Concluída' },
  Canceled: { tone: 'muted', label: 'Cancelada' },
  Failed: { tone: 'error', label: 'Falhou' }
};

export function OperationMonitor() {
  const { operation, pollingError, cancel, clearOperation } = useTef();
  const cancelAction = useAction();

  if (!operation) {
    return (
      <Card title="Monitor da operação">
        <p className="muted">Nenhuma operação. Inicie uma operação em uma das abas.</p>
      </Card>
    );
  }

  const finished = isFinal(operation.status);
  const badge = STATUS_BADGES[operation.status];

  return (
    <Card
      title={`Operação: ${TYPE_LABELS[operation.type] ?? operation.type}`}
      actions={
        finished ? (
          <button className="btn btn-light btn-sm" onClick={clearOperation}>
            Limpar
          </button>
        ) : (
          <button
            className="btn btn-danger btn-sm"
            disabled={operation.cancelRequested || cancelAction.running}
            onClick={() => void cancelAction.run(cancel)}
          >
            {operation.cancelRequested ? 'Cancelamento solicitado' : 'Cancelar'}
          </button>
        )
      }
    >
      <div className="op-meta">
        <Badge tone={badge.tone}>{badge.label}</Badge>
        {operation.documentNumber && <span>Documento <strong>{operation.documentNumber}</strong></span>}
        <span className="muted small">
          {formatDateTime(operation.createdAt)} · v{operation.version}
        </span>
      </div>
      <ErrorBox message={pollingError} />
      <ErrorBox message={cancelAction.error} />

      {!finished && (
        <div className="display">{operation.currentMessage || (operation.status === 'WaitingInput' ? 'Aguardando resposta...' : 'Processando...')}</div>
      )}

      {operation.qrCode && (
        <div className="qrcode">
          {operation.qrCode.title && <div className="qrcode-title">{operation.qrCode.title}</div>}
          <QRCodeSVG value={operation.qrCode.content} size={220} marginSize={2} />
          <code className="qrcode-content">{operation.qrCode.content}</code>
        </div>
      )}

      {operation.prompt && !finished && <PromptForm key={operation.prompt.id} prompt={operation.prompt} />}

      {operation.error && <div className="alert alert-error">{operation.error}</div>}
      {operation.result && <ResultView result={operation.result} />}

      {operation.messages.length > 0 && (
        <details className="messages">
          <summary>Mensagens do visor ({operation.messages.length})</summary>
          <ol>
            {operation.messages.map((m, i) => (
              <li key={i}>{m}</li>
            ))}
          </ol>
        </details>
      )}
      <div className="muted small mono">id {operation.id}</div>
    </Card>
  );
}
