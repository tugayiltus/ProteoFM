import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { workOrderAddress } from '../workOrders/workOrders';
import { useRefusal } from './useRefusal';
import { useRuleRuns } from './workflows';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TIME_WIDTH = 160;
const VERSION_WIDTH = 110;
const WORK_WIDTH = 240;
const RESULT_WIDTH = 240;

type Row = components['schemas']['RuleRunItem'] & Record<string, unknown>;

/** Every event to which the rule fitted, also those where the action was refused. */
export function RuleRuns({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const refusal = useRefusal();
  const address = useAddressFilter();
  const { data, error } = useRuleRuns(id, address.page);
  return (
    <ListFrame address={address} none={t('workflows.rules.runsNone')} error={error} data={data}>
      <RecordTable<Row>
        aria-label={t('workflows.rules.runs')}
        data={data?.items ?? []}
        idKey="id"
        columns={[
          {
            key: 'createdAt', header: t('notifications.when'), width: proportional(1, { minWidth: TIME_WIDTH }),
            renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
          },
          {
            key: 'number', header: t('workflows.rules.versions'), width: proportional(1, { minWidth: VERSION_WIDTH }),
            renderCell: ({ number }) => <Text>{t('workflows.rules.version', { number })}</Text>,
          },
          {
            key: 'work', header: t('notifications.work'), width: proportional(2, { minWidth: WORK_WIDTH }),
            renderCell: ({ workOrder }) => (workOrder
              ? <Link href={workOrderAddress(workOrder.id)}>{`${workOrder.number} · ${workOrder.title}`}</Link>
              : <Text color="secondary">{t('workflows.rules.hidden')}</Text>),
          },
          {
            key: 'result', header: t('workflows.rules.result'), width: proportional(2, { minWidth: RESULT_WIDTH }),
            renderCell: ({ outcome, code, made }) => (
              <VStack gap={0}>
                <Text>{outcome === 'Done' ? t('workflows.rules.done') : t('workflows.rules.refused', { reason: refusal(code) })}</Text>
                {made && <Link href={workOrderAddress(made.id)}>{t('workflows.rules.made', { number: made.number })}</Link>}
              </VStack>
            ),
          },
        ]}
      />
    </ListFrame>
  );
}
