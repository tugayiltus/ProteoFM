import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';
import { Page } from './Page';
import { ProblemBanner } from './ProblemBanner';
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

const FORBIDDEN = new ApiError(403, 'auth.forbidden');

/** Stands in place of a page that the menu of the person does not have. */
export function ClosedPage() {
  const { t } = useTranslation();
  return (
    <Page title={t('error.closedTitle')}>
      <ProblemBanner error={FORBIDDEN} endContent={<Button label={t('error.home')} href="/" />} />
      <Text color="secondary">{t('error.closedHelp')}</Text>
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
