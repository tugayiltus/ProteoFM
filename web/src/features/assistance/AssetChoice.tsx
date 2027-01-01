import { Button } from '@astryxdesign/core/Button';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { changeOf, useChangeSuggestion, type SuggestionItem } from './suggestions';

const NONE = 'none';

/** The assets that the words can mean. Two of them can have the same name, so each one shows its code and its place. */
export function AssetChoice({ item }: { item: SuggestionItem }) {
  const { t, i18n } = useTranslation();
  const change = useChangeSuggestion(item.id);
  const [chosen, setChosen] = useState<string | null>(null);
  const current = changeOf(item);
  // Nothing is chosen beforehand as long as nobody has decided. A guess of the machine must not look like a decision.
  const value = chosen ?? (item.isAssetDecided ? current.assetId ?? NONE : '');
  const save = useMutation({
    mutationFn: () => {
      const assetId = value === NONE ? null : value;
      // The place of another asset is its own one, and the server takes it from there.
      return change({ ...current, assetId, locationId: assetId === current.assetId ? current.locationId : null, isAssetDecided: true });
    },
    onSuccess: () => setChosen(null),
  });
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 0 });
  return (
    <SettingsGroup title={t('suggestions.whichAsset')} help={t(item.needsChoice ? 'suggestions.choiceNeeded' : 'suggestions.choiceMade')}>
      <VStack gap={3}>
        <ProblemBanner error={save.error} />
        {save.isSuccess && chosen === null && <Done text={t('common.saved')} />}
        <RadioList label={t('requests.asset')} value={value} onChange={setChosen}>
          {[
            ...item.assets.map(({ id, code, name, place, confidence }) => (
              <RadioListItem
                key={id} value={id} label={`${code} ${name}`}
                description={[place.map((step) => step.name).join(' › '), t('suggestions.sure', { value: percent.format(confidence) })].filter(Boolean).join(' · ')}
              />
            )),
            <RadioListItem key={NONE} value={NONE} label={t('suggestions.noneOfThem')} />,
          ]}
        </RadioList>
        <HStack>
          <Button label={t('suggestions.keepAsset')} isDisabled={value === ''} isLoading={save.isPending} onClick={() => save.mutate()} />
        </HStack>
      </VStack>
    </SettingsGroup>
  );
}
