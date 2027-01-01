import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, type TablePlugin } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { SampleMark } from '../../shell/SampleMark';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { useAmounts } from '../reports/useAmounts';
import { RemainingTime } from './RemainingTime';
import { useStatusName } from './useStatusName';
import { STATUS_COLORS, workOrderAddress, type WorkOrderItem } from './workOrders';

type Row = WorkOrderItem & Record<string, unknown>;

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 140;
const SHORT_WIDTH = 110;
/** A long first or last name stays whole, also where the columns shrink. */
const PERSON_WIDTH = 165;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 160;

/** Work below each other, with a link to the page of each. */
export function WorkOrderTable({ label, items, plugins }: {
  label: string; items: WorkOrderItem[]; plugins?: Record<string, TablePlugin<Row>>;
}) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { lasting } = useAmounts();
  return (
    <RecordTable<Row>
      aria-label={label}
      idKey="id"
      {...(plugins && { plugins })}
      data={items}
      columns={[
        {
          key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ id, title, number, isSample }) => (
            <VStack gap={0}>
              <Link href={workOrderAddress(id)}>{title}</Link>
              <Text type="supporting" color="secondary">{number}</Text>
              {isSample && <HStack><SampleMark /></HStack>}
            </VStack>
          ),
        },
        {
          key: 'status', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: ({ status: state }) => <Badge variant={STATUS_COLORS[state]} label={statusName(state)} />,
        },
        {
          key: 'priority', header: t('requestCategories.priority'), width: proportional(1, { minWidth: SHORT_WIDTH }),
          renderCell: ({ priority: level }) => <Text>{t(`priority.${level}`)}</Text>,
        },
        {
          key: 'place', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ place, asset }) => (
            <VStack gap={0}>
              <Text>{placeName(place)}</Text>
              {asset && <Text type="supporting" color="secondary">{sampleName(t, asset)}</Text>}
            </VStack>
          ),
        },
        {
          key: 'assigneeName', header: t('workOrders.responsible'), width: proportional(1, { minWidth: PERSON_WIDTH }),
          renderCell: ({ assigneeName, queueName }) => <Text>{assigneeName ?? queueName ?? '–'}</Text>,
        },
        {
          key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ dueAt, timeZone: zone, remainingMinutes }) => (
            <VStack gap={1}>
              <Text>{dueAt ? dateTimeIn(zone, dueAt) : '–'}</Text>
              <RemainingTime minutes={remainingMinutes} />
            </VStack>
          ),
        },
        {
          key: 'estimateMinutes', header: t('workOrders.estimate'), width: proportional(1, { minWidth: SHORT_WIDTH }),
          renderCell: ({ estimateMinutes }) => <Text>{estimateMinutes === null ? '–' : lasting(estimateMinutes)}</Text>,
        },
        {
          key: 'createdByName', header: t('workOrders.enteredBy'), width: proportional(1, { minWidth: PERSON_WIDTH }),
          renderCell: ({ createdByName }) => <Text>{createdByName ?? '–'}</Text>,
        },
      ]}
    />
  );
}
