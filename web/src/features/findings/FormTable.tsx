import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { inspectionAddress } from '../inspections/inspections';
import { workOrderAddress } from '../workOrders/workOrders';
import type { InspectionItem } from './findings';

const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;

/** Forms that still miss a signature or a proof. */
export function FormTable({ label, items }: { label: string; items: InspectionItem[] }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <RecordTable<InspectionItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'procedure', header: t('findings.form'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ id, procedure, isLate }) => (
            <VStack gap={1}>
              <Link href={inspectionAddress(id)}>{procedure.title}</Link>
              {isLate && <HStack><Badge variant="error" label={t('findings.overdue')} /></HStack>}
            </VStack>
          ),
        },
        {
          key: 'work', header: t('notifications.work'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ work }) => (work ? <Link href={workOrderAddress(work.id)}>{`${work.number} ${work.title}`}</Link> : <Text>–</Text>),
        },
        {
          key: 'path', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ path, asset }) => (
            <VStack gap={0}>
              <Text>{placeName(path)}</Text>
              {asset && <Text type="supporting" color="secondary">{asset.name}</Text>}
            </VStack>
          ),
        },
        {
          key: 'assigneeName', header: t('workOrders.responsible'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ assigneeName }) => <Text>{assigneeName ?? '–'}</Text>,
        },
        {
          key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ dueAt, timeZone }) => <Text>{dueAt ? dateTimeIn(timeZone, dueAt) : '–'}</Text>,
        },
      ]}
    />
  );
}
