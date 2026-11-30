import { useState } from 'react';
import { tefApi } from '../api/client';
import { useAction } from '../hooks/useAction';
import { useTef, useTefBusy } from '../hooks/TefContext';
import { isDocumentNumber } from '../utils/format';
import { Card, DocumentInput, ErrorBox, Field } from './ui';

export function PendingPanel() {
  const { startOperation } = useTef();
  const busy = useTefBusy();
  const listAction = useAction();
  const finalizeAction = useAction();
  const [listDocument, setListDocument] = useState('');
  const [documentNumber, setDocumentNumber] = useState('');
  const [fiscalDateTime, setFiscalDateTime] = useState('');
  const [message, setMessage] = useState<string | null>(null);

  const list = () =>
    listAction.run(() => startOperation(() => tefApi.startPendingTransactions({ documentNumber: listDocument || undefined })));

  const finalize = (confirm: boolean) =>
    finalizeAction.run(async () => {
      setMessage(null);
      if (!isDocumentNumber(documentNumber)) throw new Error('Informe o número do documento (somente dígitos).');
      const body = { documentNumber, fiscalDateTime: fiscalDateTime ? normalizeDateTime(fiscalDateTime) : undefined };
      const result = confirm ? await tefApi.confirmPending(body) : await tefApi.undoPending(body);
      setMessage(result.message);
    });

  return (
    <div className="grid">
      <Card title="Consultar pendências">
        <p className="muted">
          Sem documento usa a função 130 (todas as pendências). Com documento usa a função 131. O resultado aparece no
          monitor da operação, com botões para confirmar ou desfazer cada uma.
        </p>
        <Field label="Documento (opcional)">
          <DocumentInput value={listDocument} onChange={setListDocument} placeholder="Todas as pendências" />
        </Field>
        <div className="actions">
          <button className="btn" disabled={busy || listAction.running} onClick={() => void list()}>
            Listar pendências
          </button>
        </div>
        <ErrorBox message={listAction.error} />
      </Card>

      <Card title="Confirmar / desfazer manualmente">
        <Field label="Documento">
          <DocumentInput value={documentNumber} onChange={setDocumentNumber} placeholder="Número do documento" />
        </Field>
        <Field label="Data/hora fiscal original" hint="Obrigatória quando a pendência é de outro dia. Vazio = agora.">
          <input type="datetime-local" step={1} value={fiscalDateTime} onChange={(e) => setFiscalDateTime(e.target.value)} />
        </Field>
        <div className="actions">
          <button className="btn btn-success" disabled={busy || finalizeAction.running} onClick={() => void finalize(true)}>
            Confirmar
          </button>
          <button className="btn btn-danger" disabled={busy || finalizeAction.running} onClick={() => void finalize(false)}>
            Desfazer
          </button>
        </div>
        <ErrorBox message={finalizeAction.error} />
        {message && <div className="alert alert-info">{message}</div>}
      </Card>
    </div>
  );
}

/** datetime-local may omit seconds ("yyyy-MM-ddTHH:mm"). */
function normalizeDateTime(value: string): string {
  return value.length === 16 ? `${value}:00` : value;
}
