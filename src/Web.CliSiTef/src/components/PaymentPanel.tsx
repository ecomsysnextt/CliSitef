import { useEffect, useMemo, useState } from 'react';
import { tefApi } from '../api/client';
import { isFinal, type CancellationPaymentType, type SalePaymentType } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTef, useTefBusy } from '../hooks/TefContext';
import { formatCurrency, isDocumentNumber, newDocumentNumber, parseAmount } from '../utils/format';
import { Badge, Card, DocumentInput, ErrorBox, Field } from './ui';

const PAYMENT_TYPES: { value: SalePaymentType; label: string }[] = [
  { value: 'Any', label: 'Escolher no fluxo (função 0)' },
  { value: 'Debit', label: 'Débito (função 2)' },
  { value: 'Credit', label: 'Crédito (função 3)' },
  { value: 'DigitalWallet', label: 'Carteira digital (função 122)' }
];

const CANCELLATION_TYPES: { value: CancellationPaymentType; label: string }[] = [
  { value: 'Any', label: 'Escolher no fluxo (função 200)' },
  { value: 'Debit', label: 'Débito (função 211)' },
  { value: 'Credit', label: 'Crédito (função 210)' },
  { value: 'DigitalWallet', label: 'Carteira digital (função 123)' }
];

interface SplitPayment {
  operationId: string;
  amount: number;
  paymentType: SalePaymentType;
  state: 'running' | 'approved' | 'failed';
  description?: string;
}

export function PaymentPanel() {
  const { operation, startOperation } = useTef();
  const busy = useTefBusy();
  const saleAction = useAction();
  const finalizeAction = useAction();

  const [documentNumber, setDocumentNumber] = useState(newDocumentNumber());
  const [operator, setOperator] = useState('');
  const [paymentType, setPaymentType] = useState<SalePaymentType>('Any');
  const [amountText, setAmountText] = useState('10,00');
  const [split, setSplit] = useState(false);
  const [saleTotalText, setSaleTotalText] = useState('100,00');
  const [payments, setPayments] = useState<SplitPayment[]>([]);
  const [finalizeMessage, setFinalizeMessage] = useState<string | null>(null);

  // Tracks the outcome of the split payments started from this panel.
  useEffect(() => {
    if (!operation || !isFinal(operation.status)) return;
    setPayments((list) =>
      list.map((p) => {
        if (p.operationId !== operation.id || p.state !== 'running') return p;
        const tx = operation.result?.transactions[0];
        return operation.result?.success
          ? { ...p, state: 'approved', description: [tx?.cardBrandName, tx?.sitefNsu && `NSU ${tx.sitefNsu}`].filter(Boolean).join(' - ') }
          : { ...p, state: 'failed', description: operation.result?.message ?? operation.error ?? operation.status };
      })
    );
  }, [operation]);

  const approvedTotal = useMemo(
    () => payments.filter((p) => p.state === 'approved').reduce((sum, p) => sum + p.amount, 0),
    [payments]
  );
  const saleTotal = parseAmount(saleTotalText);
  const remaining = Number.isNaN(saleTotal) ? Number.NaN : Math.round((saleTotal - approvedTotal) * 100) / 100;
  const hasApproved = payments.some((p) => p.state === 'approved');
  const documentLocked = split && payments.length > 0;

  const startSale = () =>
    saleAction.run(async () => {
      const amount = parseAmount(amountText);
      if (Number.isNaN(amount) || amount <= 0) throw new Error('Informe um valor válido (ex.: 10,50).');
      if (documentNumber && !isDocumentNumber(documentNumber)) throw new Error('O documento deve conter só dígitos.');
      if (split && !documentNumber) throw new Error('No pagamento dividido o documento é obrigatório.');
      if (split && !Number.isNaN(remaining) && amount > remaining) {
        throw new Error(`O valor excede o saldo restante (${formatCurrency(remaining)}).`);
      }

      const started = await startOperation(() =>
        tefApi.startSale({
          amount,
          documentNumber: documentNumber || undefined,
          operator: operator || undefined,
          paymentType,
          confirm: !split
        })
      );
      if (started.documentNumber) setDocumentNumber(started.documentNumber);
      if (split) {
        setPayments((list) => [...list, { operationId: started.id, amount, paymentType, state: 'running' }]);
        setFinalizeMessage(null);
      }
    });

  const finalize = (confirm: boolean) =>
    finalizeAction.run(async () => {
      const result = confirm
        ? await tefApi.confirmPending({ documentNumber })
        : await tefApi.undoPending({ documentNumber });
      setFinalizeMessage(result.message || (confirm ? 'Pagamentos confirmados.' : 'Pagamentos desfeitos.'));
      setPayments([]);
      setDocumentNumber(newDocumentNumber());
    });

  return (
    <div className="grid">
      <Card title="Venda (CRT)">
        <div className="row">
          <Field label="Documento fiscal (cupom)">
            {documentLocked ? <input value={documentNumber} disabled /> : <DocumentInput value={documentNumber} onChange={setDocumentNumber} />}
          </Field>
          <Field label="Operador">
            <input value={operator} maxLength={20} onChange={(e) => setOperator(e.target.value)} />
          </Field>
        </div>
        <div className="row">
          <Field label="Valor do pagamento (R$)">
            <input value={amountText} inputMode="decimal" onChange={(e) => setAmountText(e.target.value)} />
          </Field>
          <Field label="Forma de pagamento">
            <select value={paymentType} onChange={(e) => setPaymentType(e.target.value as SalePaymentType)}>
              {PAYMENT_TYPES.map((t) => (
                <option key={t.value} value={t.value}>
                  {t.label}
                </option>
              ))}
            </select>
          </Field>
        </div>
        <label className="checkbox">
          <input type="checkbox" checked={split} disabled={payments.length > 0} onChange={(e) => setSplit(e.target.checked)} />
          Pagamento dividido (vários cartões): envia <code>confirm=false</code> e confirma tudo no final
        </label>
        {split && (
          <Field label="Total da venda (R$)">
            <input value={saleTotalText} inputMode="decimal" disabled={payments.length > 0} onChange={(e) => setSaleTotalText(e.target.value)} />
          </Field>
        )}
        <div className="actions">
          <button className="btn btn-primary" disabled={busy || saleAction.running} onClick={() => void startSale()}>
            Iniciar pagamento
          </button>
          {split && !Number.isNaN(remaining) && remaining > 0 && (
            <button className="btn btn-light" onClick={() => setAmountText(remaining.toFixed(2).replace('.', ','))}>
              Usar saldo ({formatCurrency(remaining)})
            </button>
          )}
        </div>
        <ErrorBox message={saleAction.error} />
      </Card>

      {split && (
        <Card title={`Pagamentos do documento ${documentNumber || '-'}`}>
          {payments.length === 0 ? (
            <p className="muted">Nenhum pagamento iniciado.</p>
          ) : (
            <table className="table">
              <thead>
                <tr>
                  <th>Valor</th>
                  <th>Forma</th>
                  <th>Situação</th>
                  <th>Detalhe</th>
                </tr>
              </thead>
              <tbody>
                {payments.map((p) => (
                  <tr key={p.operationId}>
                    <td>{formatCurrency(p.amount)}</td>
                    <td>{p.paymentType}</td>
                    <td>
                      {p.state === 'approved' && <Badge tone="ok">Aprovado (pendente)</Badge>}
                      {p.state === 'failed' && <Badge tone="error">Não aprovado</Badge>}
                      {p.state === 'running' && <Badge tone="info">Em andamento</Badge>}
                    </td>
                    <td>{p.description ?? '-'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          <p>
            Total: <strong>{formatCurrency(Number.isNaN(saleTotal) ? null : saleTotal)}</strong> · Aprovado:{' '}
            <strong>{formatCurrency(approvedTotal)}</strong> · Restante:{' '}
            <strong>{formatCurrency(Number.isNaN(remaining) ? null : remaining)}</strong>
          </p>
          <div className="actions">
            <button className="btn btn-success" disabled={busy || !hasApproved || finalizeAction.running} onClick={() => void finalize(true)}>
              Confirmar todas
            </button>
            <button className="btn btn-danger" disabled={busy || !hasApproved || finalizeAction.running} onClick={() => void finalize(false)}>
              Desfazer todas
            </button>
            {!hasApproved && payments.length > 0 && !busy && (
              <button className="btn btn-light" onClick={() => setPayments([])}>
                Limpar lista
              </button>
            )}
          </div>
          <ErrorBox message={finalizeAction.error} />
          {finalizeMessage && <div className="alert alert-info">{finalizeMessage}</div>}
        </Card>
      )}

      <CancellationCard />
    </div>
  );
}

function CancellationCard() {
  const { startOperation } = useTef();
  const busy = useTefBusy();
  const action = useAction();
  const [documentNumber, setDocumentNumber] = useState('');
  const [operator, setOperator] = useState('');
  const [paymentType, setPaymentType] = useState<CancellationPaymentType>('Any');

  const start = () =>
    action.run(() =>
      startOperation(() =>
        tefApi.startCancellation({ documentNumber: documentNumber || undefined, operator: operator || undefined, paymentType })
      )
    );

  return (
    <Card title="Cancelamento (CNC)">
      <p className="muted">
        A CliSiTef pede os dados da transação original (data, NSU, valor) durante o fluxo, pelos prompts.
      </p>
      <div className="row">
        <Field label="Documento fiscal">
          <DocumentInput value={documentNumber} onChange={setDocumentNumber} />
        </Field>
        <Field label="Operador">
          <input value={operator} maxLength={20} onChange={(e) => setOperator(e.target.value)} />
        </Field>
      </div>
      <Field label="Tipo">
        <select value={paymentType} onChange={(e) => setPaymentType(e.target.value as CancellationPaymentType)}>
          {CANCELLATION_TYPES.map((t) => (
            <option key={t.value} value={t.value}>
              {t.label}
            </option>
          ))}
        </select>
      </Field>
      <div className="actions">
        <button className="btn btn-danger" disabled={busy || action.running} onClick={() => void start()}>
          Iniciar cancelamento
        </button>
      </div>
      <ErrorBox message={action.error} />
    </Card>
  );
}
