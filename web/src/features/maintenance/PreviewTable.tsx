import { Banner } from '@astryxdesign/core/Banner';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { Maintainer } from './labels';
import type { PlanPreview } from './maintenance';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 160;

/** The periods that the server would make, before anything is saved. */
export function PreviewTable({ preview, isOld }: { preview: PlanPreview; isOld: boolean }) {
  const { t } = useTranslation();
  const { day, dateTimeIn } = useDates();
  const { asset, facility, location, timeZone, estimateMinutes, maintainer, periods } = preview;
  const time = (instant: string) => <Text>{dateTimeIn(timeZone, instant)}</Text>;
  return (
    <VStack gap={4}>
      {isOld && <Banner status="warning" title={t('maintenance.previewOld')} />}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.asset')}>{sampleName(t, asset)}</MetadataListItem>
        <MetadataListItem label={t('members.site')}>{facility.name}</MetadataListItem>
        <MetadataListItem label={t('requests.place')}>{placeName(location)}</MetadataListItem>
        <MetadataListItem label={t('field.timeZone')}>{timeZone}</MetadataListItem>
        <MetadataListItem label={t('workOrders.estimate')}>{t('maintenance.duration', { count: estimateMinutes })}</MetadataListItem>
        <MetadataListItem label={t('maintenance.maintainer')}><Maintainer of={maintainer} /></MetadataListItem>
      </MetadataList>
      {periods.length === 0 && <Text>{t('maintenance.noPeriods')}</Text>}
      {periods.length > 0 && (
        <Table<PlanPreview['periods'][number] & Record<string, unknown>>
          aria-label={t('maintenance.preview')}
          idKey="periodOn"
          data={periods}
          columns={[
            {
              key: 'periodOn', header: t('maintenance.period'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ periodOn }) => <Text>{day(periodOn)}</Text>,
            },
            { key: 'startsAt', header: t('maintenance.start'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: ({ startsAt }) => time(startsAt) },
            { key: 'endsAt', header: t('maintenance.end'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: ({ endsAt }) => time(endsAt) },
            { key: 'workAt', header: t('maintenance.workAt'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: ({ workAt }) => time(workAt) },
          ]}
        />
      )}
    </VStack>
  );
}
