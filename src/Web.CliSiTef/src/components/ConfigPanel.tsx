import { useEffect, useState } from 'react';
import { getApiKey, setApiKey, tefApi } from '../api/client';
import type { TefConfigurationResponse } from '../api/types';
import { useAction } from '../hooks/useAction';
import { useTef, useTefBusy } from '../hooks/TefContext';
import { formatDateTime } from '../utils/format';
import { Badge, Card, ErrorBox, Field, KeyValue } from './ui';

export function ConfigPanel() {
  const { status, statusError, refreshStatus } = useTef();
  const busy = useTefBusy();
  const [apiKey, setApiKeyInput] = useState(getApiKey());
  const [savedMessage, setSavedMessage] = useState<string | null>(null);
  const [config, setConfig] = useState<TefConfigurationResponse | null>(null);
  const configAction = useAction();
  const initAction = useAction();

  const loadConfig = () => configAction.run(async () => setConfig(await tefApi.getConfiguration()));

  useEffect(() => {
    void loadConfig();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const saveApiKey = () => {
    setApiKey(apiKey.trim());
    setSavedMessage(apiKey.trim() ? 'Chave salva para esta aba do navegador.' : 'Chave removida.');
    void refreshStatus();
    void loadConfig();
  };

  const initialize = () =>
    initAction.run(async () => {
      await tefApi.initialize();
      await refreshStatus();
    });

  return (
    <div className="grid">
      <Card title="Conexão com a API">
        <p className="muted">
          As chamadas são enviadas para <code>/api</code> e repassadas pelo servidor do Vite ao Api.CliSiTef
          (padrão <code>http://127.0.0.1:5080</code>, alterável com <code>VITE_API_TARGET</code>).
        </p>
        <Field label="API Key (header X-Api-Key)" hint="Necessária apenas quando Api:ApiKey estiver configurada. Fica só no sessionStorage.">
          <input type="password" value={apiKey} autoComplete="off" onChange={(e) => setApiKeyInput(e.target.value)} />
        </Field>
        <div className="actions">
          <button className="btn" onClick={saveApiKey}>
            Salvar chave
          </button>
          <a className="btn btn-light" href="/swagger" target="_blank" rel="noreferrer">
            Abrir Swagger
          </a>
        </div>
        {savedMessage && <div className="alert alert-info">{savedMessage}</div>}
      </Card>

      <Card
        title="Status da CliSiTef"
        actions={
          <button className="btn btn-light btn-sm" onClick={() => void refreshStatus()}>
            Atualizar
          </button>
        }
      >
        <ErrorBox message={statusError} />
        {status && (
          <KeyValue
            items={[
              ['Inicializada', status.initialized ? <Badge tone="ok">Sim</Badge> : <Badge tone="error">Não</Badge>],
              ['Código de inicialização', status.initializationCode ?? '-'],
              ['Mensagem', status.initializationMessage],
              ['Inicializada em', formatDateTime(status.initializedAt)],
              ['Ocupada', status.busy ? <Badge tone="warn">Sim</Badge> : <Badge tone="muted">Não</Badge>],
              ['Operação atual', status.currentOperationId],
              ['Pasta CliSiTef', status.cliSiTefFolder]
            ]}
          />
        )}
        <div className="actions">
          <button className="btn" disabled={busy || initAction.running} onClick={() => void initialize()}>
            {initAction.running ? 'Inicializando...' : 'Reinicializar CliSiTef'}
          </button>
        </div>
        <ErrorBox message={initAction.error} />
      </Card>

      <Card
        title="Configuração TEF (servidor)"
        actions={
          <button className="btn btn-light btn-sm" onClick={() => void loadConfig()}>
            Recarregar
          </button>
        }
      >
        <ErrorBox message={configAction.error} />
        {config && (
          <KeyValue
            items={[
              ['IP do SiTef', config.serverIp],
              ['Loja', config.storeId],
              ['Terminal', config.terminalId],
              ['CNPJ do estabelecimento', config.storeCnpj],
              ['CNPJ da software house', config.softwareHouseCnpj],
              ['Porta do pinpad', config.pinPadPort],
              ['Mensagem do pinpad', config.pinPadMessage],
              ['Verificar pinpad', config.pinPadCheck ? 'Sim' : 'Não'],
              ['QR Code no pinpad', config.pinPadQrCode ? 'Sim' : 'Não (retornado na API)'],
              ['Comunicação externa', config.externalCommunicationType || '(padrão)'],
              ['Timeout dos prompts', `${config.promptTimeoutSeconds} s`],
              ['Criar CliSiTef.ini se ausente', config.createIniIfMissing ? 'Sim' : 'Não'],
              ['Cultura', config.culture],
              ['Pasta CliSiTef', config.cliSiTefFolder]
            ]}
          />
        )}
        <p className="muted small">
          Somente leitura. Para alterar, edite a seção <code>Tef</code> do <code>appsettings.json</code> da API e
          reinicie o serviço. A senha do supervisor não é exposta.
        </p>
      </Card>
    </div>
  );
}
