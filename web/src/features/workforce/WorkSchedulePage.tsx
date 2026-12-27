import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { SchedulePanel } from './SchedulePanel';
import { usePlannedSites, WORKFORCE_ADDRESS } from './workforce';

/** Who does what and when in a site, with the load of each shift. */
export default function WorkSchedulePage() {
  const { t } = useTranslation();
  const { timeZone } = useSignedIn().organization;
  const address = useAddressFilter();
  const { sites, error } = usePlannedSites();
  const site = sites?.find(({ id }) => id === address.id('site')) ?? sites?.[0];
  return (
    <Page title={t('schedule.title')} actions={<Link href={inSite(WORKFORCE_ADDRESS, site?.id ?? null)}>{t('workforce.title')}</Link>}>
      <ProblemBanner error={error} />
      {!sites && !error && <Spinner label={t('common.loading')} />}
      {sites?.length === 0 && <EmptyState title={t('schedule.noSite')} headingLevel={2} />}
      {sites && site && <SchedulePanel key={site.id} sites={sites} site={{ ...site, timeZone: site.timeZone ?? timeZone }} address={address} />}
    </Page>
  );
}
