import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useLocationTree } from '../locations/locations';
import { orderAddress } from '../purchasing/purchasing';
import { useMoney } from '../purchasing/useMoney';
import { SiteFilter } from '../reports/SiteFilter';
import { MONTHS, useMonthName, useOpenCommitments, type OpenCommitment } from './annual';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 160;

/** What was ordered and has not become a cost yet. Each line leads to its order. */
export function CommitmentsTab({ id, address }: { id: string; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { money } = useMoney();
  const monthName = useMonthName();
  const { data: tree } = useLocationTree();
  const month = MONTHS.find((one) => one.toString() === address.text('month')) ?? null;
  const { data, error } = useOpenCommitments(id, { facilityId: address.id('site'), month }, address.page);
  return (
    <VStack gap={6}>
      <Text color="secondary">{t('annualBudgets.commitmentsHelp')}</Text>
      {data?.isWithoutOrders && <Text>{t('annualBudgets.commitmentsPart')}</Text>}
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewStockCosts']} />
            <Selector
              label={t('annualBudgets.month')}
              placeholder={t('annualBudgets.wholeYear')}
              value={month?.toString() ?? null}
              onChange={(next) => address.change('month', next)}
              options={MONTHS.map((one) => ({ value: one.toString(), label: monthName(one) }))}
              hasClear
            />
          </>
        )}
        none={t('annualBudgets.noCommitments')}
        error={error}
        data={data}
      >
        <RecordTable<OpenCommitment & Record<string, unknown>>
          aria-label={t('annualBudgets.commitments')}
          data={(data?.items ?? []).map((item) => ({ ...item, key: `${item.orderLineId} ${item.facilityId} ${item.isReceived} ${item.expectedOn}` }))}
          idKey="key"
          columns={[
            {
              key: 'orderNumber', header: t('purchases.order'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ orderId, orderNumber }) => <Link href={orderAddress(orderId)}>{orderNumber}</Link>,
            },
            {
              key: 'partName', header: t('parts.part'), width: proportional(2, { minWidth: CELL_WIDTH }),
              renderCell: ({ partName, facilityId }) => (
                <VStack gap={0.5}>
                  <Text>{partName}</Text>
                  <Text type="supporting" color="secondary">{tree?.find((site) => site.id === facilityId)?.name}</Text>
                </VStack>
              ),
            },
            {
              key: 'expectedOn', header: t('annualBudgets.countsIn'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ isReceived, expectedOn }) => (
                <VStack gap={0.5}>
                  <Text>{day(expectedOn)}</Text>
                  <Text type="supporting" color="secondary">{t(isReceived ? 'annualBudgets.received' : 'annualBudgets.notReceived')}</Text>
                </VStack>
              ),
            },
            {
              key: 'amount', header: t('costs.amount'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ amount, currency }) => <Text>{money(amount, currency)}</Text>,
            },
          ]}
        />
      </ListFrame>
    </VStack>
  );
}
