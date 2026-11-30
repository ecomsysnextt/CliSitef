import { useState } from 'react';
import { tefApi } from '../api/client';
import type { DocumentRequest, TefOperationResponse } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTef, useTefBusy } from '../hooks/TefContext';
import { Card, DocumentInput, ErrorBox, Field } from './ui';

interface OperationButton {
  label: string;
  description: string;
  start: (body: DocumentRequest) => Promise<TefOperationResponse>;
}

const OPERATIONS: OperationButton[] = [
  { label: 'Menu administrativo (ADM)', description: 'Reimpressão, relatórios, configurações do SiTef.', start: tefApi.startAdministrative },
  { label: 'Teste de ativação (ATV)', description: 'Verifica a comunicação com o SiTef.', start: () => tefApi.startActivation() },
  { label: 'Recarga de celular', description: 'Função 300.', start: tefApi.startMobileRecharge },
  { label: 'Correspondente bancário', description: 'Função 310.', start: tefApi.startBankingCorrespondent },
  { label: 'Recarga via correspondente', description: 'Função 669.', start: tefApi.startBankingCorrespondentRecharge }
];

export function OtherOperationsPanel() {
  const { startOperation } = useTef();
  const busy = useTefBusy();
  const action = useAction();
  const [documentNumber, setDocumentNumber] = useState('');

  const start = (op: OperationButton) =>
    action.run(() => startOperation(() => op.start({ documentNumber: documentNumber || undefined })));

  return (
    <div className="grid">
      <Card title="Operações administrativas e serviços">
        <Field label="Documento (opcional)">
          <DocumentInput value={documentNumber} onChange={setDocumentNumber} />
        </Field>
        <div className="op-list">
          {OPERATIONS.map((op) => (
            <div key={op.label} className="op-item">
              <div>
                <strong>{op.label}</strong>
                <div className="muted small">{op.description}</div>
              </div>
              <button className="btn" disabled={busy || action.running} onClick={() => void start(op)}>
                Iniciar
              </button>
            </div>
          ))}
        </div>
        <ErrorBox message={action.error} />
      </Card>
    </div>
  );
}
