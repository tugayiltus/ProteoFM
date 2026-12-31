import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { ANNUAL_PLANS_ADDRESS, useAnnualFigures } from './annual';
import { CommitmentsTab } from './CommitmentsTab';
import { FiguresTab } from './FiguresTab';
import { VersionsTab } from './VersionsTab';

const TABS = ['figures', 'commitments', 'versions'] as const;

/** One plan of a year: its numbers, the orders that wait to become costs, and its versions. */
export default function PlanPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const address = useAddressFilter();
  const panelId = useId();
  const { data } = useAnnualFigures(id, address.id('site'));
  const tab = oneOf(TABS, address.text('tab')) ?? 'figures';
  return (
    <Page
      title={data ? t('annualBudgets.planOf', { year: data.year, currency: data.currency }) : t('annualBudgets.plan')}
      actions={<Link href={ANNUAL_PLANS_ADDRESS}>{t('annualBudgets.title')}</Link>}
    >
      <TabList
        role="tablist"
        aria-label={t('annualBudgets.planSections')}
        value={tab}
        onChange={(value) => address.changeAll({ tab: value, month: null, by: null, version: null })}
        hasDivider
      >
        {TABS.map((value) => <Tab key={value} value={value} label={t(`annualBudgets.planTabs.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} role="tabpanel" aria-label={t(`annualBudgets.planTabs.${tab}`)}>
        {tab === 'figures' && <FiguresTab id={id} address={address} />}
        {tab === 'versions' && <VersionsTab id={id} address={address} />}
        {tab === 'commitments' && <CommitmentsTab id={id} address={address} />}
      </VStack>
    </Page>
  );
}
