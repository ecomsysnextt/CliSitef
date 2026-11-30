import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { TefProvider } from './hooks/TefContext';
import './styles.css';

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <TefProvider>
      <App />
    </TefProvider>
  </StrictMode>
);
