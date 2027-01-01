import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useFigures } from '../reportCatalogue/useFigures';
import { typeName } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS, workOrderAddress } from '../workOrders/workOrders';
import { StepMenu, type ChooseStep } from './WorkSteps';

type OperationWork = components['schemas']['OperationWork'];

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const ACTIONS_WIDTH = 100;

/** The works behind one count, each with a link to the work itself. The times are those of the site. */
export function OperationWorksTable({ name, works, onStep }: { name: string; works: OperationWork[]; onStep: ChooseStep }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { amount } = useFigures();
  const width = proportional(1, { minWidth: CELL_WIDTH });
  const timeOf = ({ workMinutes }: OperationWork) => {
    if (workMinutes === null) {
      return t('operationViews.timeHidden');
    }

    return workMinutes === 0 ? t('operationViews.gap.NoTime') : amount(workMinutes, 'Minutes');
  };
  const responsibleOf = ({ hidesPerson, assigneeName, queueName }: OperationWork) => (
    hidesPerson ? t('operationViews.personHidden') : assigneeName ?? queueName ?? t('operationViews.noPerson')
  );
  const when = (key: 'createdAt' | 'dueAt' | 'closedAt', header: string) => ({
    key, header, width,
    renderCell: ({ [key]: instant, timeZone }: OperationWork) => (
      <Text>{instant ? dateTimeIn(timeZone, instant) : t('operationViews.nothing')}</Text>
    ),
  });
  return (
    <VStack gap={2}>
      <Text type="supporting" color="secondary">{t('operationViews.siteTimes')}</Text>
      <RecordTable<OperationWork & Record<string, unknown>>
        aria-label={name}
        idKey="id"
        data={works}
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
          ...(works.some(({ actions }) => actions !== null) ? [{
            key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
            renderCell: ({ id, number, actions }: OperationWork) => actions && <StepMenu work={{ id, number, actions }} onStep={onStep} />,
          }] : []),
          {
            key: 'status', header: t('requests.status'), width,
            renderCell: ({ status }) => <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />,
          },
          { key: 'priority', header: t('requestCategories.priority'), width, renderCell: ({ priority }) => <Text>{t(`priority.${priority}`)}</Text> },
          { key: 'workType', header: t('approvals.workType'), width, renderCell: ({ workType }) => <Text>{typeName(t, workType)}</Text> },
          { key: 'facilityName', header: t('members.site'), width, renderCell: ({ facilityName }) => <Text>{facilityName}</Text> },
          { key: 'assigneeName', header: t('workOrders.responsible'), width, renderCell: (work) => <Text>{responsibleOf(work)}</Text> },
          when('createdAt', t('reports.created')),
          when('dueAt', t('workOrders.due')),
          when('closedAt', t('reports.closed')),
          { key: 'workMinutes', header: t('reports.workTime'), width, renderCell: (work) => <Text>{timeOf(work)}</Text> },
        ]}
      />
    </VStack>
  );
}
