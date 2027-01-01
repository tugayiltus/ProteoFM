import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../reports/useAmounts';
import type { PilotResult } from './pilots';

type Gap = PilotResult['signal']['longestGaps'][number];

const CELL_WIDTH = 150;
const MINUTE = 60_000;

/** How many hours of the days had values at all, and where the longest gaps are. */
export function PilotSignal({ signal }: { signal: PilotResult['signal'] }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { count, hours, lasting, share } = useAmounts();
  const { coveragePercent, testCoveragePercent, hoursWithoutValues, gaps, longestGaps } = signal;
  return (
    <VStack gap={3}>
      <Heading level={2}>{t('pilots.signal')}</Heading>
      <Text>{t('pilots.signalHelp')}</Text>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('pilots.coverage')}>{share(coveragePercent)}</MetadataListItem>
        <MetadataListItem label={t('pilots.testCoverage')}>{share(testCoveragePercent)}</MetadataListItem>
        <MetadataListItem label={t('pilots.hoursWithout')}>{hours(hoursWithoutValues)}</MetadataListItem>
        <MetadataListItem label={t('pilots.gaps')}>{count(gaps)}</MetadataListItem>
      </MetadataList>
      {longestGaps.length > 0 && (
        <Table<Gap & Record<string, unknown>>
          aria-label={t('pilots.longestGaps')}
          idKey="startAt"
          data={longestGaps}
          columns={[
            {
              key: 'startAt', header: t('pilots.gapFrom'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ startAt }) => <Text>{dateTime(startAt)}</Text>,
            },
            {
              key: 'endAt', header: t('pilots.gapUntil'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ endAt }) => <Text>{dateTime(endAt)}</Text>,
            },
            {
              key: 'length', header: t('pilots.length'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ startAt, endAt }) => <Text>{lasting((Date.parse(endAt) - Date.parse(startAt)) / MINUTE)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}
