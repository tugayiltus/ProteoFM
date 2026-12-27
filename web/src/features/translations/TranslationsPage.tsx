import { VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { GlossaryTab } from './GlossaryTab';
import { ReviewTab } from './ReviewTab';
import { SettingsTab } from './SettingsTab';

const TABS = ['settings', 'glossary', 'review'] as const;

/** How the content of an organization reaches people who read another language. */
export default function TranslationsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const panelId = useId();
  const tab = oneOf(TABS, address.text('tab')) ?? 'settings';
  return (
    <Page title={t('translations.title')}>
      <TabList role="tablist" aria-label={t('translations.sections')} value={tab} onChange={(next) => address.change('tab', next)} hasDivider>
        {TABS.map((value) => <Tab key={value} value={value} label={t(`translations.tab.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} gap={6} role="tabpanel" aria-label={t(`translations.tab.${tab}`)}>
        {tab === 'settings' && <SettingsTab />}
        {tab === 'glossary' && <GlossaryTab />}
        {tab === 'review' && <ReviewTab />}
      </VStack>
    </Page>
  );
}
