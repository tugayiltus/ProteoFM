import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';

export const ListLink = () => <Link href="/locations">{useTranslation().t('locations.all')}</Link>;

/** The page of a location while it is being read, or when that is not possible. */
export function WaitingForLocation({ error }: { error: Error | null }) {
  const { t } = useTranslation();
  return (
    <Page title={t('locations.title')} actions={<ListLink />}>
      {error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />}
    </Page>
  );
}
