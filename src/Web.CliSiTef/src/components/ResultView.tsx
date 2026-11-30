import { useState } from 'react';
import { tefApi } from '../api/client';
import type { PendingTransaction, TefOperationResult, TefTransactionData } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTefBusy } from '../hooks/TefContext';
import { formatCurrency, formatSitefDateTime, toFiscalDateTime } from '../utils/format';
import { Badge, ErrorBox, KeyValue } from './ui';

export function ResultView({ result }: { result: TefOperationResult }) {
  return (
    <div className="result">
      <div className={`alert ${result.success ? 'alert-success' : 'alert-error'}`}>
        <strong>{result.success ? 'Sucesso' : 'Não concluída'}</strong> · código {result.returnCode}
        {result.message && <> · {result.message}</>}
      </div>

      {result.capturedValue !== undefined && (
        <KeyValue items={[['Valor capturado', <code key="v">{result.capturedValue}</code>]]} />
      )}

      {result.pendingConfirmation && result.documentNumber && (
        <PendingActions documentNumber={result.documentNumber} text={`Transação aprovada e pendente de confirmação (confirm=false). Confirmar/desfazer vale para todas as pendências do documento ${result.documentNumber}.`} />
      )}

      {result.pendingTransactions && <PendingList items={result.pendingTransactions} />}

      {result.transactions.map((tx, index) => (
        <TransactionView key={tx.id} tx={tx} index={index + 1} />
      ))}
    </div>
  );
}

function TransactionView({ tx, index }: { tx: TefTransactionData; index: number }) {
  const [showFields, setShowFields] = useState(false);
  return (
    <div className="transaction">
      <h3>
        Transação {index} {tx.operationHeader && <span className="muted">· {tx.operationHeader}</span>}
      </h3>
      <KeyValue
        items={[
          ['Valor', formatCurrency(tx.amount)],
          ['Documento', tx.documentNumber],
          ['NSU SiTef', tx.sitefNsu],
          ['NSU Host', tx.hostNsu],
          ['Autorização', tx.authorizationCode],
          ['Data/hora', formatSitefDateTime(tx.transactionDate, tx.transactionTime)],
          ['Rede', [tx.acquirerCode, tx.acquirerName].filter(Boolean).join(' - ')],
          ['Bandeira', [tx.cardBrandCode, tx.cardBrandName].filter(Boolean).join(' - ')],
          ['Instituição', tx.institutionName],
          ['Modalidade', [tx.paymentModality, tx.paymentGroup, tx.paymentSubgroup].filter(Boolean).join(' / ')],
          ['Cartão', tx.cardBin || tx.cardLastDigits ? `${tx.cardBin ?? '******'} ... ${tx.cardLastDigits ?? '****'}` : ''],
          ['NFC-e: CNPJ credenciadora', tx.nfceAcquirerCnpj],
          ['NFC-e: bandeira', tx.nfceCardBrand],
          ['NFC-e: autorização', tx.nfceAuthorizationNumber],
          ['Código de controle', tx.controlCode]
        ]}
      />
      <div className="receipts">
        <Receipt title="Via do cliente" lines={tx.customerReceipt} />
        <Receipt title="Via do estabelecimento" lines={tx.merchantReceipt} />
      </div>
      <button className="btn btn-light btn-sm" onClick={() => setShowFields((v) => !v)}>
        {showFields ? 'Ocultar' : 'Mostrar'} campos brutos ({tx.fields.length})
      </button>
      {showFields && (
        <table className="table table-compact">
          <thead>
            <tr>
              <th>Código</th>
              <th>Índice</th>
              <th>Valor</th>
            </tr>
          </thead>
          <tbody>
            {tx.fields.map((f, i) => (
              <tr key={`${f.code}-${f.index}-${i}`}>
                <td>{f.code}</td>
                <td>{f.index}</td>
                <td className="mono">{f.value}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}

function Receipt({ title, lines }: { title: string; lines: string[] }) {
  if (lines.length === 0) return null;
  return (
    <div className="receipt">
      <div className="receipt-title">{title}</div>
      <pre>{lines.join('\n')}</pre>
      <button className="btn btn-light btn-sm" onClick={() => void navigator.clipboard?.writeText(lines.join('\n'))}>
        Copiar
      </button>
    </div>
  );
}

function PendingList({ items }: { items: PendingTransaction[] }) {
  if (items.length === 0) return <p className="muted">Nenhuma transação pendente.</p>;
  return (
    <table className="table">
      <thead>
        <tr>
          <th>Documento</th>
          <th>Data fiscal</th>
          <th>Função</th>
          <th>Valor</th>
          <th />
        </tr>
      </thead>
      <tbody>
        {items.map((p, i) => (
          <tr key={`${p.documentNumber}-${i}`}>
            <td>{p.documentNumber}</td>
            <td>{formatPendingDate(p)}</td>
            <td>{[p.functionCode, p.functionDescription].filter((v) => v !== undefined && v !== '').join(' - ') || '-'}</td>
            <td>{formatCurrency(p.amount)}</td>
            <td>
              <PendingActions documentNumber={p.documentNumber} fiscalDateTime={toFiscalDateTime(p.fiscalDate, p.fiscalTime)} compact />
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function formatPendingDate(p: PendingTransaction): string {
  const iso = toFiscalDateTime(p.fiscalDate, p.fiscalTime);
  if (!iso) return [p.fiscalDate, p.fiscalTime].filter(Boolean).join(' ') || '-';
  const [date, time] = iso.split('T');
  return `${date.split('-').reverse().join('/')} ${time}`;
}

function PendingActions({
  documentNumber,
  fiscalDateTime,
  text,
  compact
}: {
  documentNumber: string;
  fiscalDateTime?: string;
  text?: string;
  compact?: boolean;
}) {
  const busy = useTefBusy();
  const action = useAction();
  const [done, setDone] = useState<string | null>(null);

  const finalize = (confirm: boolean) =>
    action.run(async () => {
      const body = { documentNumber, fiscalDateTime };
      const result = confirm ? await tefApi.confirmPending(body) : await tefApi.undoPending(body);
      setDone(result.message || (confirm ? 'Confirmada.' : 'Desfeita.'));
    });

  if (done) return <Badge tone="ok">{done}</Badge>;

  return (
    <div className={compact ? 'actions actions-compact' : 'alert alert-warn'}>
      {text && <div>{text}</div>}
      <div className="actions">
        <button className="btn btn-success btn-sm" disabled={busy || action.running} onClick={() => void finalize(true)}>
          Confirmar
        </button>
        <button className="btn btn-danger btn-sm" disabled={busy || action.running} onClick={() => void finalize(false)}>
          Desfazer
        </button>
      </div>
      <ErrorBox message={action.error} />
    </div>
  );
}
