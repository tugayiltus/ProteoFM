import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { problemText } from '../../shell/problemText';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { ManualTable, Section } from './labels';
import { useAskForSteps, useAssetManuals } from './manualSuggestions';
import { manualLabel, type ManualItem } from './manuals';

/** Asks for steps from one of the manuals. The latest one is offered first. */
function AskForSteps({ assetId, usable }: { assetId: string; usable: ManualItem[] }) {
  const { t } = useTranslation();
  const ask = useAskForSteps(assetId);
  const [chosen, setChosen] = useState<string | null>(null);
  // The manual can have ended while the page was open. The latest one takes its place then.
  const manual = usable.find(({ id }) => id === chosen) ?? usable[0];
  useFocusAfter(ask.isPending);
  return (
    <>
      <ProblemBanner error={ask.error} />
      <Unconfirmed error={ask.error} />
      {ask.data === null && <Banner role="status" status="warning" container="card" title={t('manualSteps.answerMissing')} />}
      {manual && (
        <>
          {usable.length > 1 && (
            <Selector
              label={t('manualSteps.from')}
              value={manual.id}
              options={usable.map((one) => ({ value: one.id, label: manualLabel(one) }))}
              onChange={setChosen}
            />
          )}
          <Text type="supporting" color="secondary">{t('manualSteps.askHelp')}</Text>
          <HStack><Button label={t('manualSteps.ask')} isLoading={ask.isPending} onClick={() => ask.mutate(manual.id)} /></HStack>
        </>
      )}
    </>
  );
}

/** The manuals that fit an asset, or in words why there is none. */
export function AssetManuals({ assetId, canAsk }: { assetId: string; canAsk: boolean }) {
  const { t } = useTranslation();
  const { data, error } = useAssetManuals(assetId);
  // A manual that is in force can still wait for the check of its file.
  const usable = data?.manuals.filter(({ file }) => file?.scanState === 'Clean') ?? [];
  return (
    <Section title={t('manuals.title')} help={t('manualSteps.fitting')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.reason && (
        <Banner status="info" container="card" title={t('manualSteps.noneToUse')} description={problemText(t, data.reason)} />
      )}
      {data && data.manuals.length > 0 && <ManualTable label={t('manuals.title')} items={data.manuals} />}
      {data && canAsk && <AskForSteps assetId={assetId} usable={usable} />}
    </Section>
  );
}
