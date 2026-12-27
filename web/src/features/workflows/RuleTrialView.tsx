import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { workOrderAddress } from '../workOrders/workOrders';
import { useRefusal } from './useRefusal';
import type { RuleTrial } from './workflows';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const WORK_WIDTH = 240;
const RESULT_WIDTH = 240;

type Row = RuleTrial['items'][number] & { id: string } & Record<string, unknown>;

/** What the draft would do with work as it is now. */
export function RuleTrialView({ trial: { checked, fitting, items } }: { trial: RuleTrial }) {
  const { t } = useTranslation();
  const refusal = useRefusal();
  return (
    <VStack gap={3}>
      <VStack gap={1} role="status">
        <Text>{fitting === 0 ? t('workflows.rules.fitsNone') : t('workflows.rules.checked', { count: checked, fitting })}</Text>
        {fitting > items.length && <Text color="secondary">{t('workflows.rules.shown', { count: items.length })}</Text>}
      </VStack>
      {items.length > 0 && (
        <Table<Row>
          aria-label={t('workflows.rules.trial')}
          data={items.map((item) => ({ ...item, id: item.workOrder.id }))}
          idKey="id"
          columns={[
            {
              key: 'work', header: t('notifications.work'), width: proportional(2, { minWidth: WORK_WIDTH }),
              renderCell: ({ workOrder: { id, number, title } }) => <Link href={workOrderAddress(id)}>{`${number} · ${title}`}</Link>,
            },
            {
              key: 'result', header: t('workflows.rules.result'), width: proportional(2, { minWidth: RESULT_WIDTH }),
              renderCell: ({ refusal: code }) => (
                <Text>{code ? t('workflows.rules.wouldNot', { reason: refusal(code) }) : t('workflows.rules.would')}</Text>
              ),
            },
          ]}
        />
      )}
    </VStack>
  );
}
