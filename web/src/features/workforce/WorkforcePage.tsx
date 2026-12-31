import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { AffectedTab } from './AffectedTab';
import { AssignmentTab } from './AssignmentTab';
import { LeaveTab } from './LeaveTab';
import { OwnTab } from './OwnTab';
import { PeopleTab } from './PeopleTab';
import { ShiftsTab } from './ShiftsTab';
import { SitePicker } from './SitePicker';
import { SkillsTab } from './SkillsTab';
import { WorkTab } from './WorkTab';
import { ZonesTab } from './ZonesTab';
import { CONFLICTS_ADDRESS, SCHEDULE_ADDRESS, usePlannedSites } from './workforce';

const PLANNER_TABS = ['work', 'people', 'shifts', 'skills', 'zones', 'leave', 'affected', 'assignment', 'own'] as const;
const OWN_TABS = ['own'] as const;
type SiteTab = Exclude<(typeof PLANNER_TABS)[number], 'own'>;

/** A section about one site. Who plans no site sees that instead. */
function SiteSection({ tab, address, onChange }: {
  tab: SiteTab; address: ReturnType<typeof useAddressFilter>; onChange: (values: Record<string, string>) => void;
}) {
  const { t } = useTranslation();
  const { timeZone } = useSignedIn().organization;
  const { sites, error } = usePlannedSites();
  const chosen = sites?.find(({ id }) => id === address.id('site')) ?? sites?.[0];
  if (!sites || !chosen) {
    return (
      <>
        <ProblemBanner error={error} />
        {!sites && !error && <Spinner label={t('common.loading')} />}
        {sites && <EmptyState title={t('schedule.noSite')} headingLevel={2} />}
      </>
    );
  }

  const site = { ...chosen, timeZone: chosen.timeZone ?? timeZone };
  return (
    <VStack gap={6}>
      <HStack><SitePicker sites={sites} value={site.id} onChange={(next) => onChange({ site: next })} /></HStack>
      {tab === 'work' && <WorkTab key={site.id} site={site.id} address={address} />}
      {tab === 'people' && <PeopleTab key={site.id} site={site} address={address} />}
      {tab === 'shifts' && <ShiftsTab key={site.id} site={site.id} address={address} />}
      {tab === 'skills' && <SkillsTab address={address} />}
      {tab === 'zones' && <ZonesTab key={site.id} site={site.id} address={address} />}
      {tab === 'leave' && <LeaveTab key={site.id} site={site} address={address} />}
      {tab === 'affected' && <AffectedTab key={site.id} site={site} address={address} />}
      {tab === 'assignment' && <AssignmentTab key={site.id} site={site.id} />}
    </VStack>
  );
}

/** The work of a site, its people with their shifts, skills, zones and leave, and what concerns only the signed-in person. */
export default function WorkforcePage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const panelId = useId();
  const canPlan = isAllowedSomewhere(useSignedIn(), 'ManageWorkOrders');
  const tabs = canPlan ? PLANNER_TABS : OWN_TABS;
  const tab = oneOf(tabs, address.text('tab')) ?? tabs[0];
  // Another section is another list, so its search, filters and page start again.
  const change = (values: Record<string, string>) => address.changeAll({ search: null, state: null, status: null, ...values });
  return (
    <Page
      title={t('workforce.title')}
      actions={canPlan && (
        <HStack gap={3} wrap="wrap">
          <Link href={inSite(SCHEDULE_ADDRESS, address.id('site'))}>{t('schedule.title')}</Link>
          <Link href={inSite(CONFLICTS_ADDRESS, address.id('site'))}>{t('workforce.outside.title')}</Link>
        </HStack>
      )}
    >
      {tabs.length > 1 && (
        <TabList role="tablist" aria-label={t('workforce.sections')} value={tab} onChange={(next) => change({ tab: next })} hasDivider>
          {tabs.map((value) => <Tab key={value} value={value} label={t(`workforce.${value}`)} panelId={panelId} />)}
        </TabList>
      )}
      <VStack id={panelId} {...(tabs.length > 1 && { role: 'tabpanel', 'aria-label': t(`workforce.${tab}`) })}>
        {tab === 'own' ? <OwnTab address={address} /> : <SiteSection tab={tab} address={address} onChange={change} />}
      </VStack>
    </Page>
  );
}
