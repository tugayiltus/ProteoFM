import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { RecordTable } from '../../shell/RecordTable';
import { SampleMark } from '../../shell/SampleMark';
import { useDates } from '../../shell/useDates';
import { assetAction, assetAddress } from '../assets/assets';
import { workOrderAction, workOrderAddress } from '../workOrders/workOrders';

type ActivityItem = components['schemas']['ActivityItem'];

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const RECORD_WIDTH = 220;
const CELL_WIDTH = 150;

/** What people did with work orders and assets. The times are those of the site. */
export function ActivityTable({ items }: { items: ActivityItem[] }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <RecordTable<ActivityItem & Record<string, unknown>>
      aria-label={t('activity.title')}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'title', header: t('activity.record'), width: proportional(2, { minWidth: RECORD_WIDTH }),
          renderCell: ({ subject, subjectId, title, label, isSample }) => (
            <VStack gap={0}>
              <Link href={subject === 'Asset' ? assetAddress(subjectId) : workOrderAddress(subjectId)}>{title}</Link>
              <Text type="supporting" color="secondary">{label}</Text>
              {isSample && <HStack><SampleMark /></HStack>}
            </VStack>
          ),
        },
        {
          key: 'action', header: t('activity.what'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ subject, action }) => (
            <Text>{subject === 'Asset' ? t(`assets.${assetAction(action)}`) : t(`workOrders.${workOrderAction(action)}`)}</Text>
          ),
        },
        {
          key: 'actorName', header: t('members.person'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ actorName }) => <Text>{actorName ?? '–'}</Text>,
        },
        {
          key: 'occurredAt', header: t('activity.when'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ occurredAt, timeZone }) => <Text>{dateTimeIn(timeZone, occurredAt)}</Text>,
        },
      ]}
    />
  );
}
