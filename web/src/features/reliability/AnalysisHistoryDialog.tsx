import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useAnalysisHistory, type Analysis, type Rating } from './analyses';

function Values({ rating: { effect, cause, control, ...rating }, isActive }: { rating: Rating; isActive: boolean }) {
  const { t } = useTranslation();
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      <MetadataListItem label={t('analyses.effect')}>{effect}</MetadataListItem>
      <MetadataListItem label={t('analyses.cause')}>{cause}</MetadataListItem>
      <MetadataListItem label={t('analyses.control')}>{control ?? t('analyses.noControl')}</MetadataListItem>
      <MetadataListItem label={t('analyses.severity')}>{rating.severity}</MetadataListItem>
      <MetadataListItem label={t('analyses.occurrence')}>{rating.occurrence}</MetadataListItem>
      <MetadataListItem label={t('analyses.detection')}>{rating.detection}</MetadataListItem>
      <MetadataListItem label={t('analyses.state')}>{t(isActive ? 'departments.active' : 'departments.inactive')}</MetadataListItem>
    </MetadataList>
  );
}

/** What an analysis says now, and what it said before each change with the reason of that change. */
export function AnalysisHistoryDialog({ analysis: { id, failureMode, rating, isActive }, targetName, onClose }: {
  analysis: Analysis; targetName: string; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { data, error, refetch } = useAnalysisHistory(id);
  return (
    <EditDialog
      title={t('analyses.historyTitle', { name: failureMode })}
      subtitle={targetName}
      error={error}
      isUnsaved={false}
      isSaving={false}
      onReload={() => void refetch()}
      onClose={onClose}
    >
      <VStack gap={3}>
        <Heading level={4} accessibilityLevel={3}>{t('analyses.now')}</Heading>
        <Values rating={rating} isActive={isActive} />
      </VStack>
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text>{t('analyses.unchanged')}</Text>}
      {data?.map((change) => (
        <VStack key={change.id} gap={3}>
          <Heading level={4} accessibilityLevel={3}>{t('analyses.until', { time: dateTime(change.changedAt) })}</Heading>
          <Text>{t('analyses.changedBy', { name: change.changedBy ?? t('reliability.formerMember'), reason: change.reason })}</Text>
          <Values rating={change.rating} isActive={change.isActive} />
        </VStack>
      ))}
    </EditDialog>
  );
}
