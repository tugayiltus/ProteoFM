import '@astryxdesign/core/reset.css';
import '@astryxdesign/core/astryx.css';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter } from 'react-router';
import { App } from './App';
import { firstLocale, startI18n } from './i18n';
import { routes } from './routes';

const root = document.getElementById('root');
if (!root) {
  throw new Error('The page has no root element.');
}

const i18n = await startI18n(firstLocale());
createRoot(root).render(
  <StrictMode>
    <App router={createBrowserRouter(routes)} i18n={i18n} />
  </StrictMode>,
);
