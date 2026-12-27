import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { AssignmentTab } from './AssignmentTab';
import { PeopleTab } from './PeopleTab';
import { ShiftsTab } from './ShiftsTab';
import { SitePicker } from './SitePicker';
import { SkillsTab } from './SkillsTab';
import { WorkTab } from './WorkTab';
import { SCHEDULE_ADDRESS, usePlannedSites } from './workforce';

const TABS = ['work', 'people', 'shifts', 'skills', 'assignment'] as const;

/** The work of a site, its people, their shifts and skills, and how far the assistant may assign work. */
export default function WorkforcePage() {
  const { t } = useTranslation();
  const { timeZone } = useSignedIn().organization;
  const address = useAddressFilter();
  const panelId = useId();
  const { sites, error } = usePlannedSites();
  const site = sites?.find(({ id }) => id === address.id('site')) ?? sites?.[0];
  const tab = oneOf(TABS, address.text('tab')) ?? 'work';
  // Another section is another list, so its search, state and page start again.
  const change = (values: Record<string, string>) => address.changeAll({ search: null, state: null, ...values });
  return (
    <Page title={t('workforce.title')} actions={<Link href={inSite(SCHEDULE_ADDRESS, site?.id ?? null)}>{t('schedule.title')}</Link>}>
      <ProblemBanner error={error} />
      {!sites && !error && <Spinner label={t('common.loading')} />}
      {sites?.length === 0 && <EmptyState title={t('schedule.noSite')} headingLevel={2} />}
      {sites && site && (
        <VStack gap={6}>
          <HStack><SitePicker sites={sites} value={site.id} onChange={(next) => change({ site: next })} /></HStack>
          <TabList role="tablist" aria-label={t('workforce.sections')} value={tab} onChange={(next) => change({ tab: next })} hasDivider>
            {TABS.map((value) => <Tab key={value} value={value} label={t(`workforce.${value}`)} panelId={panelId} />)}
          </TabList>
          <VStack id={panelId} role="tabpanel" aria-label={t(`workforce.${tab}`)}>
            {tab === 'work' && <WorkTab key={site.id} site={site.id} address={address} />}
            {tab === 'people' && <PeopleTab key={site.id} site={{ ...site, timeZone: site.timeZone ?? timeZone }} address={address} />}
            {tab === 'shifts' && <ShiftsTab key={site.id} site={site.id} address={address} />}
            {tab === 'skills' && <SkillsTab address={address} />}
            {tab === 'assignment' && <AssignmentTab key={site.id} site={site.id} />}
          </VStack>
        </VStack>
      )}
    </Page>
  );
}
