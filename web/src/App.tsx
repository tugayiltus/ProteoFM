import { LinkProvider } from '@astryxdesign/core/Link';
import { InternationalizationProvider } from '@astryxdesign/core/i18n';
import { Theme } from '@astryxdesign/core/theme';
import { QueryClientProvider } from '@tanstack/react-query';
import type { i18n as Texts } from 'i18next';
import { useEffect, useState, type ReactNode } from 'react';
import { I18nextProvider, useTranslation } from 'react-i18next';
import type { createBrowserRouter } from 'react-router';
import { RouterProvider } from 'react-router/dom';
import { createQueryClient } from './api/queries';
import { defaultThemeSlug, themes } from './astryx-themes';
import { componentTexts } from './i18n';
import { AppLink } from './shell/AppLink';

function ComponentTexts({ children }: { children: ReactNode }) {
  const { i18n } = useTranslation();
  const locale = i18n.language;
  useEffect(() => {
    document.documentElement.lang = locale;
  }, [locale]);
  return (
    <InternationalizationProvider locale={locale} messages={{ [locale]: componentTexts(i18n, locale) }}>
      {children}
    </InternationalizationProvider>
  );
}

export function App({ router, i18n }: { router: ReturnType<typeof createBrowserRouter>; i18n: Texts }) {
  const [client] = useState(createQueryClient);
  return (
    <I18nextProvider i18n={i18n}>
      <Theme theme={themes[defaultThemeSlug]}>
        <ComponentTexts>
          <LinkProvider component={AppLink}>
            <QueryClientProvider client={client}>
              <RouterProvider router={router} />
            </QueryClientProvider>
          </LinkProvider>
        </ComponentTexts>
      </Theme>
    </I18nextProvider>
  );
}
