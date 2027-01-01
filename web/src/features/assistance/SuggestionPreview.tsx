import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { problemText } from '../../shell/problemText';
import { useDates } from '../../shell/useDates';
import { useSuggestionPreview, type SuggestionItem } from './suggestions';
import { useFieldNames } from './useFieldNames';
import { useSiteZone } from './useSiteZone';

/** What would probably happen after the approval. It books nobody and nothing. */
export function SuggestionPreview({ item }: { item: SuggestionItem }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const zone = useSiteZone(item.facilityId);
  const names = useFieldNames();
  const { data, error } = useSuggestionPreview(item);
  const time = (instant: string | null) => (instant ? dateTimeIn(zone, instant) : t('suggestions.notKnown'));
  return (
    <SettingsGroup title={t('suggestions.preview')} help={t('suggestions.previewHelp')}>
      <VStack gap={3}>
        <ProblemBanner error={error} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {data && (
          <>
            {data.missing.length > 0 && <Text>{t('suggestions.missing', { fields: data.missing.map(names).join(', ') })}</Text>}
            <MetadataList label={HALF_FOR_LABELS}>
              <MetadataListItem label={t('requests.asset')}>
                {data.asset ? `${data.asset.code} ${data.asset.name}` : t(data.needsChoice ? 'suggestions.notChosen' : 'suggestions.notKnown')}
              </MetadataListItem>
              <MetadataListItem label={t('approvals.team')}>{data.team?.name ?? t('suggestions.notKnown')}</MetadataListItem>
              <MetadataListItem label={t('departments.department')}>{data.department?.name ?? t('suggestions.notKnown')}</MetadataListItem>
              <MetadataListItem label={t('suggestions.possiblePerson')}>{data.person?.name ?? t('suggestions.notKnown')}</MetadataListItem>
              <MetadataListItem label={t('suggestions.startsAt')}>{time(data.startsAt)}</MetadataListItem>
              <MetadataListItem label={t('suggestions.endsAt')}>{time(data.endsAt)}</MetadataListItem>
            </MetadataList>
            {data.refusal && <Text>{t('suggestions.noProposal', { reason: problemText(t, data.refusal) })}</Text>}
          </>
        )}
      </VStack>
    </SettingsGroup>
  );
}
