import { VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { RoleProfilesTab } from './RoleProfilesTab';
import { RulesTab } from './RulesTab';
import { StatusNamesTab } from './StatusNamesTab';

const TABS = ['rules', 'roles', 'states'] as const;

/** What an organization decides about its own way of work: rules, roles, and the names of states. */
export default function WorkflowsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const panelId = useId();
  const tab = oneOf(TABS, address.text('tab')) ?? 'rules';
  return (
    <Page title={t('workflows.title')}>
      <TabList role="tablist" aria-label={t('workflows.sections')} value={tab} onChange={(next) => address.change('tab', next)} hasDivider>
        {TABS.map((value) => <Tab key={value} value={value} label={t(`workflows.tab.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} gap={4} role="tabpanel" aria-label={t(`workflows.tab.${tab}`)}>
        {tab === 'rules' && <RulesTab />}
        {tab === 'roles' && <RoleProfilesTab />}
        {tab === 'states' && <StatusNamesTab />}
      </VStack>
    </Page>
  );
}
