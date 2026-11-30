import { useState } from 'react';
import { ConfigPanel } from './components/ConfigPanel';
import { OperationMonitor } from './components/OperationMonitor';
import { OtherOperationsPanel } from './components/OtherOperationsPanel';
import { PaymentPanel } from './components/PaymentPanel';
import { PendingPanel } from './components/PendingPanel';
import { PinPadPanel } from './components/PinPadPanel';
import { RequestLogPanel } from './components/RequestLogPanel';
import { Badge } from './components/ui';
import { useTef } from './hooks/TefContext';

const TABS = [
  { id: 'config', label: 'Configuração e status', render: () => <ConfigPanel /> },
  { id: 'pinpad', label: 'Pinpad', render: () => <PinPadPanel /> },
  { id: 'payments', label: 'Pagamentos', render: () => <PaymentPanel /> },
  { id: 'pending', label: 'Pendências', render: () => <PendingPanel /> },
  { id: 'other', label: 'Outras operações', render: () => <OtherOperationsPanel /> },
  { id: 'log', label: 'Log', render: () => <RequestLogPanel /> }
] as const;

type TabId = (typeof TABS)[number]['id'];

export function App() {
  const [tab, setTab] = useState<TabId>('config');
  const { status, statusError } = useTef();

  return (
    <div className="app">
      <header className="topbar">
        <div className="brand">
          CliSiTef <span className="muted">· teste da API</span>
        </div>
        <div className="topbar-status">
          {statusError ? (
            <Badge tone="error">API indisponível</Badge>
          ) : !status ? (
            <Badge tone="muted">Conectando...</Badge>
          ) : (
            <>
              <Badge tone={status.initialized ? 'ok' : 'error'}>
                {status.initialized ? 'CliSiTef inicializada' : 'CliSiTef não inicializada'}
              </Badge>
              <Badge tone={status.busy ? 'warn' : 'muted'}>{status.busy ? 'Ocupada' : 'Livre'}</Badge>
            </>
          )}
        </div>
      </header>

      <nav className="tabs">
        {TABS.map((t) => (
          <button key={t.id} className={`tab ${tab === t.id ? 'tab-active' : ''}`} onClick={() => setTab(t.id)}>
            {t.label}
          </button>
        ))}
      </nav>

      <main className="layout">
        {/* All panels stay mounted so form state (e.g. split payments) survives tab switches. */}
        <div className="layout-main">
          {TABS.map((t) => (
            <div key={t.id} hidden={tab !== t.id}>
              {t.render()}
            </div>
          ))}
        </div>
        <aside className="layout-side">
          <OperationMonitor />
        </aside>
      </main>
    </div>
  );
}
