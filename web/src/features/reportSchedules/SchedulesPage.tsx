import { VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { DeliveriesTab } from './DeliveriesTab';
import { PlansTab } from './PlansTab';
import { DELIVERIES_TAB } from './schedules';

const TABS = ['plans', DELIVERIES_TAB] as const;

/** Reports that go out by themselves, and what became of each delivery. */
export default function SchedulesPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const panelId = useId();
  const tab = oneOf(TABS, address.text('tab')) ?? TABS[0];
  return (
    <Page title={t('nav.reportSchedules')}>
      <TabList
        role="tablist"
        aria-label={t('reportSchedules.sections')}
        value={tab}
        onChange={(next) => address.changeAll({ tab: next, schedule: null })}
        hasDivider
      >
        {TABS.map((value) => <Tab key={value} value={value} label={t(`reportSchedules.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} role="tabpanel" aria-label={t(`reportSchedules.${tab}`)}>
        {tab === 'plans' ? <PlansTab address={address} /> : <DeliveriesTab address={address} />}
      </VStack>
    </Page>
  );
}
