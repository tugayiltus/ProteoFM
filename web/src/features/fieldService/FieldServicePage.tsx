import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { SCHEDULE_ADDRESS, WORKFORCE_ADDRESS } from '../workforce/workforce';
import { CallsTab } from './CallsTab';
import { DayTab } from './DayTab';
import { MyVisitsTab } from './MyVisitsTab';
import { NEW_CALL_ADDRESS } from './fieldService';

const PLANNER_TABS = ['calls', 'day', 'mine'] as const;
const TECHNICIAN_TABS = ['mine'] as const;

/** The call centre, the day of the technicians, and the visits of the person. Without the right to plan only the last part is there. */
export default function FieldServicePage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const panelId = useId();
  const canPlan = isAllowedSomewhere(useSignedIn(), 'ManageWorkOrders');
  const tabs = canPlan ? PLANNER_TABS : TECHNICIAN_TABS;
  const tab = oneOf(tabs, address.text('tab')) ?? tabs[0];
  const site = address.id('site');
  return (
    <Page
      title={t('fieldService.title')}
      actions={canPlan && (
        <>
          <Button label={t('fieldService.takeCall')} variant="primary" href={address.carryTo(NEW_CALL_ADDRESS, {})} />
          <Link href={inSite(WORKFORCE_ADDRESS, site)}>{t('workforce.title')}</Link>
          <Link href={inSite(SCHEDULE_ADDRESS, site)}>{t('schedule.title')}</Link>
        </>
      )}
    >
      {tabs.length > 1 && (
        // Another part is another list, so its search and page start again. The site stays.
        <TabList
          role="tablist"
          aria-label={t('fieldService.sections')}
          value={tab}
          onChange={(next) => address.changeAll({ search: null, tab: next })}
          hasDivider
        >
          {tabs.map((value) => <Tab key={value} value={value} label={t(`fieldService.tab.${value}`)} panelId={panelId} />)}
        </TabList>
      )}
      <VStack id={panelId} {...(tabs.length > 1 && { role: 'tabpanel', 'aria-label': t(`fieldService.tab.${tab}`) })}>
        {tab === 'calls' && <CallsTab address={address} />}
        {tab === 'day' && <DayTab address={address} />}
        {tab === 'mine' && <MyVisitsTab address={address} />}
      </VStack>
    </Page>
  );
}
