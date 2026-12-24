import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { useTranslation } from 'react-i18next';
import { Page } from './Page';
import { PublicPage } from './PublicPage';

export function NotFoundPage() {
  const { t } = useTranslation();
  return (
    <Page title={t('error.notFoundTitle')}>
      <EmptyState
        title={t('error.notFoundHelp')}
        headingLevel={2}
        actions={<Button label={t('error.home')} variant="primary" href="/" />}
      />
    </Page>
  );
}

/** Replaces the app when a page breaks. React writes the reason to the console. */
export function BrokenPage() {
  const { t } = useTranslation();
  return (
    <PublicPage title={t('error.pageTitle')} intro={t('error.pageHelp')}>
      <Button label={t('error.reload')} variant="primary" onClick={() => window.location.reload()} />
    </PublicPage>
  );
}
