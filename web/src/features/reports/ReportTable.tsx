import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { FigureTable } from '../../shell/FigureTable';
import { useDates } from '../../shell/useDates';
import { typeName } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS, workOrderAddress } from '../workOrders/workOrders';
import { useAmounts } from './useAmounts';

type ReportRow = components['schemas']['WorkOrderReportRow'];

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;

/** The work that the report has counted. The times are those of the site. */
export function ReportTable({ rows }: { rows: ReportRow[] }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { hoursOf } = useAmounts();
  const when = (key: 'createdAt' | 'dueAt' | 'closedAt', header: string) => ({
    key, header, width: proportional(1, { minWidth: CELL_WIDTH }),
    renderCell: ({ [key]: instant, timeZone }: ReportRow) => <Text>{instant ? dateTimeIn(timeZone, instant) : '–'}</Text>,
  });
  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('workOrders.title')}</Heading>
      <FigureTable<ReportRow & Record<string, unknown>>
        aria-label={t('workOrders.title')}
        idKey="id"
        data={rows}
        columns={[
          {
            key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
            renderCell: ({ id, title, number }) => (
              <VStack gap={0}>
                <Link href={workOrderAddress(id)}>{title}</Link>
                <Text type="supporting" color="secondary">{number}</Text>
              </VStack>
            ),
          },
          {
            key: 'status', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ status }) => <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />,
          },
          {
            key: 'priority', header: t('requestCategories.priority'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ priority }) => <Text>{t(`priority.${priority}`)}</Text>,
          },
          {
            key: 'workType', header: t('approvals.workType'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ workType }) => <Text>{typeName(t, workType)}</Text>,
          },
          {
            key: 'facilityName', header: t('members.site'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ facilityName }) => <Text>{facilityName}</Text>,
          },
          {
            key: 'assigneeName', header: t('workOrders.responsible'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ assigneeName, queueName }) => <Text>{assigneeName ?? queueName ?? '–'}</Text>,
          },
          when('createdAt', t('reports.created')),
          when('dueAt', t('workOrders.due')),
          when('closedAt', t('reports.closed')),
          {
            key: 'workMinutes', header: t('reports.workTime'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ workMinutes }) => <Text>{hoursOf(workMinutes)}</Text>,
          },
        ]}
      />
    </VStack>
  );
}
