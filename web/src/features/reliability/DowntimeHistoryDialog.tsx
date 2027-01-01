import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useDowntime, type DowntimeItem, type DowntimeValues } from './reliability';

interface Props { assetName: string; timeZone: string; downtime: DowntimeItem; onClose: () => void }

function Values({ values, timeZone }: { values: DowntimeValues; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { isPlanned, startedAt, endedAt, failureMode, reason, effect, rootCause, work } = values;
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      <MetadataListItem label={t('reliability.kind')}>{t(isPlanned ? 'reliability.PlannedStop' : 'reliability.UnplannedStop')}</MetadataListItem>
      <MetadataListItem label={t('fieldWork.startedAt')}>{dateTimeIn(timeZone, startedAt)}</MetadataListItem>
      <MetadataListItem label={t('fieldWork.endedAt')}>{endedAt ? dateTimeIn(timeZone, endedAt) : t('reliability.goingOn')}</MetadataListItem>
      {!isPlanned && <MetadataListItem label={t('failureModes.mode')}>{failureMode?.name ?? t('reliability.unknown')}</MetadataListItem>}
      <MetadataListItem label={t('reliability.reason')}>{reason}</MetadataListItem>
      <MetadataListItem label={t('reliability.effect')}>{effect ?? '–'}</MetadataListItem>
      <MetadataListItem label={t('reliability.rootCause')}>{rootCause ?? '–'}</MetadataListItem>
      <MetadataListItem label={t('reliability.work')}>{work ? `${work.number} ${work.title}` : '–'}</MetadataListItem>
    </MetadataList>
  );
}

/** Who recorded a downtime. A machine is no person, and its signal decides nothing about the work. */
function Recorded({ downtime: { machine, recordedByName, recordedAt }, timeZone }: { downtime: DowntimeItem; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const time = dateTimeIn(timeZone, recordedAt);
  if (!machine) {
    return (
      <Text type="supporting" color="secondary">
        {t('reliability.recordedBy', { name: recordedByName ?? t('reliability.formerMember'), time })}
      </Text>
    );
  }

  return (
    <VStack gap={1}>
      <Text>{t('machines.openedBy', { device: machine.device, system: machine.sourceSystem, code: machine.code, time })}</Text>
      <Text>{t('machines.endApprovesNothing')}</Text>
    </VStack>
  );
}

/** All that is known about one downtime, and what stood there before each correction. */
export function DowntimeHistoryDialog({ assetName, timeZone, downtime, onClose }: Props) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error, refetch } = useDowntime(downtime);
  const person = (name: string | null) => name ?? t('reliability.formerMember');
  return (
    <EditDialog
      title={t('reliability.details')}
      subtitle={assetName}
      error={error}
      isUnsaved={false}
      isSaving={false}
      onReload={() => void refetch()}
      onClose={onClose}
    >
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <VStack gap={2}>
            <Values values={data.downtime.values} timeZone={timeZone} />
            <Recorded downtime={data.downtime} timeZone={timeZone} />
          </VStack>
          {data.corrections.map(({ before, reason, correctedByName, correctedAt }) => (
            <VStack key={correctedAt} gap={2}>
              <Heading level={4} accessibilityLevel={3}>{t('reliability.before', { time: dateTimeIn(timeZone, correctedAt) })}</Heading>
              <Text>{t('reliability.correctedBy', { name: person(correctedByName), reason })}</Text>
              <Values values={before} timeZone={timeZone} />
            </VStack>
          ))}
        </VStack>
      )}
    </EditDialog>
  );
}
