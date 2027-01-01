import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { PROPOSAL_STATES, proposalAddress, useAllWarehouses, useProposals, WAREHOUSES_ADDRESS, type ProposalItem } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const TEXT_WIDTH = 140;

/** Orders that the server proposes because a part runs low. Nothing is ordered before a person accepts. */
export default function ProposalsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { amount } = useAmounts();
  const address = useAddressFilter();
  const state = oneOf(PROPOSAL_STATES, address.text('decision'));
  const warehouseId = address.id('warehouse');
  const { data: warehouses, error: warehousesError } = useAllWarehouses();
  const { data, error } = useProposals({ state, warehouseId }, address.page);
  return (
    <Page title={t('proposals.title')} actions={<Link href={WAREHOUSES_ADDRESS}>{t('warehouses.all')}</Link>}>
      <Text color="secondary">{t('proposals.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('warehouses.warehouse')}
              value={warehouseId}
              placeholder={t('warehouses.any')}
              options={(warehouses ?? []).map(({ id, code, name }) => ({ value: id, label: `${code} · ${name}` }))}
              onChange={(value) => address.change('warehouse', value)}
              hasClear
              hasSearch
            />
            <Selector
              label={t('locations.state')}
              value={state}
              placeholder={t('members.anyState')}
              options={PROPOSAL_STATES.map((value) => ({ value, label: t(`proposals.states.${value}`) }))}
              onChange={(value) => address.change('decision', value)}
              hasClear
            />
          </>
        )}
        none={t('proposals.none')}
        isNoneForFilters
        error={error ?? warehousesError}
        data={data}
      >
        <RecordTable<ProposalItem & Record<string, unknown>>
          aria-label={t('proposals.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'partName',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, partName, sku, state: decision }) => (
                <VStack gap={1}>
                  <Link href={proposalAddress(id)}>{partName}</Link>
                  <Text color="secondary">{sku}</Text>
                  <HStack><Badge variant={decision === 'Open' ? 'warning' : 'neutral'} label={t(`proposals.states.${decision}`)} /></HStack>
                </VStack>
              ),
            },
            { key: 'warehouseName', header: t('warehouses.warehouse'), width: proportional(1, { minWidth: TEXT_WIDTH }) },
            {
              key: 'quantity',
              header: t('proposals.quantity'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ quantity, unit }) => <Text>{amount(quantity, unit)}</Text>,
            },
            {
              key: 'createdAt',
              header: t('proposals.createdAt'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
