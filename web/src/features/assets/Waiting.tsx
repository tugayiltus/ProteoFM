import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';

/** The page of an asset while it is being read, or when that is not possible. */
export function Waiting({ error }: { error: Error | null }) {
  const { t } = useTranslation();
  return (
    <Page title={t('assets.title')} actions={<Link href="/assets">{t('assets.all')}</Link>}>
      {error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />}
    </Page>
  );
}
