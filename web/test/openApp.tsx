import { render } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter } from 'react-router';
import { vi } from 'vitest';
import { App } from '../src/App';
import { startI18n, type Locale } from '../src/i18n';
import { routes } from '../src/routes';
import type { FakeApi } from './fakeApi';

/** Opens a page of the whole app, with the providers and routes of production. */
export async function openApp(path: string, server: FakeApi, locale: Locale = 'en') {
  vi.stubGlobal('fetch', server.handle);
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  const i18n = await startI18n(locale);
  const view = render(<App router={router} i18n={i18n} />);
  const address = () => {
    const { pathname, search } = router.state.location;
    return pathname + search;
  };
  return { ...view, address, router, user: userEvent.setup() };
}
