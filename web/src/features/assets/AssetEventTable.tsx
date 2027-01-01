import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useMoney } from '../purchasing/useMoney';
import type { AssetEventItem } from './assetEvents';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const TEXT_WIDTH = 220;

/** The steps in the life of an asset. The server leaves out what the person may not see. */
export function AssetEventTable({ events }: { events: readonly AssetEventItem[] }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { money } = useMoney();
  return (
    <RecordTable<AssetEventItem & Record<string, unknown>>
      aria-label={t('assetLife.events')}
      data={[...events]}
      idKey="id"
      columns={[
        {
          key: 'kind',
          header: t('assetLife.kind'),
          width: proportional(1, { minWidth: NAME_WIDTH }),
          renderCell: ({ kind, occurredOn, endsOn }) => (
            <VStack gap={1}>
              <Text weight="semibold">{t(`assetLife.kinds.${kind}`)}</Text>
              <Text color="secondary">{endsOn ? t('period.span', { from: day(occurredOn), to: day(endsOn) }) : day(occurredOn)}</Text>
            </VStack>
          ),
        },
        {
          key: 'facilityName',
          header: t('assetLife.where'),
          width: proportional(1, { minWidth: NAME_WIDTH }),
          renderCell: ({ facilityName, recordedBy }) => (
            <VStack gap={1}>
              <Text>{facilityName}</Text>
              {recordedBy && <Text color="secondary">{recordedBy}</Text>}
            </VStack>
          ),
        },
        {
          key: 'note',
          header: t('assetLife.details'),
          width: proportional(2, { minWidth: TEXT_WIDTH }),
          renderCell: ({ vendorName, reference, note, amount, currency }) => (
            <VStack gap={1}>
              {amount !== null && currency !== null && <Text>{money(amount, currency)}</Text>}
              {[vendorName, reference, note].map((text, index) => text && <Text key={['vendor', 'reference', 'note'][index]}>{text}</Text>)}
            </VStack>
          ),
        },
      ]}
    />
  );
}
