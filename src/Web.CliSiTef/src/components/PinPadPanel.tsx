import { useState } from 'react';
import { tefApi } from '../api/client';
import type { PersonDocumentType, PinPadStatusResponse } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTef, useTefBusy } from '../hooks/TefContext';
import { Badge, Card, ErrorBox, Field, KeyValue } from './ui';

// Lib.CliSitef MensagemExibidaEnum (most useful values).
const OPEN_FIELD_MESSAGES: { value: string; label: string }[] = [
  { value: 'DigiteCpf', label: 'Digite o CPF' },
  { value: 'DigiteCnpj', label: 'Digite o CNPJ' },
  { value: 'DigiteDDDTelefone', label: 'Digite DDD + telefone' },
  { value: 'DigiteTelefone', label: 'Digite o telefone' },
  { value: 'DigiteRg', label: 'Digite o RG' },
  { value: 'Digite4UltimosDigitos', label: 'Digite os 4 últimos dígitos' },
  { value: 'DigiteCodigoSeguranca', label: 'Digite o código de segurança' },
  { value: 'DigiteDataDDMMAAAA', label: 'Digite a data (DDMMAAAA)' },
  { value: 'DataNascimentoDDMMAAAA', label: 'Data de nascimento (DDMMAAAA)' },
  { value: 'DigiteIdentificacao', label: 'Digite a identificação' },
  { value: 'CodigoFidelidade', label: 'Código de fidelidade' },
  { value: 'DigiteQuantidade', label: 'Digite a quantidade' },
  { value: 'NumeroMesa', label: 'Número da mesa' },
  { value: 'CodigoVendedor', label: 'Código do vendedor' }
];

export function PinPadPanel() {
  const { startOperation } = useTef();
  const busy = useTefBusy();
  const [pinpad, setPinpad] = useState<PinPadStatusResponse | null>(null);
  const checkAction = useAction();
  const openFieldAction = useAction();
  const documentAction = useAction();

  const [message, setMessage] = useState('DigiteCpf');
  const [minLength, setMinLength] = useState(11);
  const [maxLength, setMaxLength] = useState(11);
  const [timeout, setTimeoutSeconds] = useState(60);
  const [documentType, setDocumentType] = useState<PersonDocumentType>('Cpf');

  const check = () => checkAction.run(async () => setPinpad(await tefApi.checkPinPad()));

  const startOpenField = () =>
    openFieldAction.run(() =>
      startOperation(() =>
        tefApi.startOpenField({ message, minLength, maxLength, inactivityTimeoutSeconds: timeout })
      )
    );

  const startDocument = () =>
    documentAction.run(() => startOperation(() => tefApi.startPinPadDocument({ documentType })));

  return (
    <div className="grid">
      <Card title="Verificar pinpad">
        <p className="muted">Consulta se o pinpad está conectado (VerificaPresencaPinPad).</p>
        <div className="actions">
          <button className="btn" disabled={busy || checkAction.running} onClick={() => void check()}>
            {checkAction.running ? 'Verificando...' : 'Verificar pinpad'}
          </button>
        </div>
        <ErrorBox message={checkAction.error} />
        {pinpad && (
          <KeyValue
            items={[
              ['Conectado', pinpad.connected ? <Badge tone="ok">Sim</Badge> : <Badge tone="error">Não</Badge>],
              ['Código', pinpad.code],
              ['Mensagem', pinpad.message]
            ]}
          />
        )}
      </Card>

      <Card title="Capturar dado digitado (campo aberto - função 789)">
        <Field label="Mensagem exibida no pinpad">
          <select value={message} onChange={(e) => setMessage(e.target.value)}>
            {OPEN_FIELD_MESSAGES.map((m) => (
              <option key={m.value} value={m.value}>
                {m.label}
              </option>
            ))}
          </select>
        </Field>
        <div className="row">
          <Field label="Tamanho mínimo">
            <input type="number" min={0} value={minLength} onChange={(e) => setMinLength(Number(e.target.value))} />
          </Field>
          <Field label="Tamanho máximo">
            <input type="number" min={1} value={maxLength} onChange={(e) => setMaxLength(Number(e.target.value))} />
          </Field>
          <Field label="Timeout (s)" hint="0 = sem limite">
            <input type="number" min={0} value={timeout} onChange={(e) => setTimeoutSeconds(Number(e.target.value))} />
          </Field>
        </div>
        <div className="actions">
          <button className="btn" disabled={busy || openFieldAction.running} onClick={() => void startOpenField()}>
            Solicitar no pinpad
          </button>
        </div>
        <ErrorBox message={openFieldAction.error} />
      </Card>

      <Card title="CPF/CNPJ direto no pinpad">
        <p className="muted">
          Usa ObtemDadoPinPadDiretoEx. <strong>Não pode ser cancelada</strong> pela API: o cliente precisa digitar
          ou cancelar no próprio pinpad.
        </p>
        <Field label="Documento">
          <select value={documentType} onChange={(e) => setDocumentType(e.target.value as PersonDocumentType)}>
            <option value="Cpf">CPF</option>
            <option value="Cnpj">CNPJ</option>
          </select>
        </Field>
        <div className="actions">
          <button className="btn" disabled={busy || documentAction.running} onClick={() => void startDocument()}>
            Capturar no pinpad
          </button>
        </div>
        <ErrorBox message={documentAction.error} />
      </Card>
    </div>
  );
}
