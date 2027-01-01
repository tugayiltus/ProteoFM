import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { SampleMark } from '../../shell/SampleMark';
import { sampleName } from '../../shell/samples';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { typeName } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS } from '../workOrders/workOrders';
import { callAddress, type ServiceCallItem } from './fieldService';
import { useMeasures } from './useMeasures';

type Row = ServiceCallItem & { id: string } & Record<string, unknown>;

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;

/** The calls below each other. The link takes the filters and the page along, so that the way back finds them. */
export function CallTable({ items, address }: { items: ServiceCallItem[]; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { span } = useMeasures();
  return (
    <RecordTable<Row>
      aria-label={t('fieldService.tab.calls')}
      idKey="id"
      verticalAlign="top"
      data={items.map((item) => ({ ...item, id: item.work.id }))}
      columns={[
        {
          key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ work: { id, title, number, isSample } }) => (
            <VStack gap={0}>
              <Link href={address.carryTo(callAddress(id), {})}>{title}</Link>
              <Text type="supporting" color="secondary">{number}</Text>
              {isSample && <HStack><SampleMark /></HStack>}
            </VStack>
          ),
        },
        {
          key: 'callerName', header: t('fieldService.caller'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ callerName, documentNumber }) => (
            <VStack gap={0}>
              <Text>{callerName ?? '–'}</Text>
              {documentNumber && <Text type="supporting" color="secondary">{documentNumber}</Text>}
            </VStack>
          ),
        },
        {
          key: 'source', header: t('fieldService.source'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ source }) => <Text>{t(`fieldService.sources.${source}`)}</Text>,
        },
        {
          key: 'openedByName', header: t('fieldService.openedBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ openedByName }) => <Text>{openedByName ?? '–'}</Text>,
        },
        {
          key: 'assignee', header: t('workOrders.responsible'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ work: { assigneeName, queueName } }) => <Text>{assigneeName ?? queueName ?? '–'}</Text>,
        },
        {
          key: 'place', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ work: { place, asset } }) => (
            <VStack gap={0}>
              <Text>{placeName(place)}</Text>
              {asset && <Text type="supporting" color="secondary">{sampleName(t, asset)}</Text>}
            </VStack>
          ),
        },
        {
          key: 'createdAt', header: t('fieldService.openedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ work: { createdAt, timeZone } }) => <Text>{dateTimeIn(timeZone, createdAt)}</Text>,
        },
        {
          key: 'workType', header: t('approvals.workType'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ workType }) => <Text>{typeName(t, workType)}</Text>,
        },
        {
          key: 'callerDepartment', header: t('departments.department'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ callerDepartment }) => <Text>{callerDepartment ?? '–'}</Text>,
        },
        {
          key: 'priority', header: t('requestCategories.priority'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ work: { priority } }) => <Text>{t(`priority.${priority}`)}</Text>,
        },
        {
          key: 'status', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ work: { status } }) => <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />,
        },
        {
          key: 'lateMinutes', header: t('fieldService.delay'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ lateMinutes }) => (
            lateMinutes === null ? <Text>–</Text> : <Text weight="semibold">{t('fieldService.lateBy', { time: span(lateMinutes) })}</Text>
          ),
        },
      ]}
    />
  );
}
