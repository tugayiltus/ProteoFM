import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { WorkName } from './PartName';
import { useSerials, type SerialUse } from './parts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 150;

const STATES = ['out', 'back'] as const;

type Row = SerialUse & Record<string, unknown>;

/** Which work took which numbered piece of a part. */
export function SerialList({ partId }: { partId: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const state = oneOf(STATES, address.text('serials'));
  const { data, error } = useSerials({ partId, serial: address.search.trim(), isOut: state && state === 'out' }, address.page);
  return (
    <VStack gap={4}>
      <Text color="secondary">{t('serials.help')}</Text>
      <ListFrame
        address={address}
        searchLabel={t('serials.search')}
        filters={(
          <Selector
            label={t('serials.state')}
            value={state}
            placeholder={t('serials.any')}
            options={STATES.map((value) => ({ value, label: t(`serials.${value}`) }))}
            onChange={(value) => address.change('serials', value)}
            hasClear
          />
        )}
        none={t('serials.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('parts.tabs.serials')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'serial',
              header: t('assets.serialNumber'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ serial }) => <Text weight="semibold">{serial}</Text>,
            },
            {
              key: 'workOrderNumber',
              header: t('stock.work'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ workOrderId, workOrderNumber }) => <WorkName id={workOrderId} number={workOrderNumber} />,
            },
            {
              key: 'issuedAt',
              header: t('serials.issuedAt'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ issuedAt }) => <Text>{dateTime(issuedAt)}</Text>,
            },
            {
              key: 'returnedAt',
              header: t('serials.returnedAt'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ returnedAt }) => <Text>{returnedAt ? dateTime(returnedAt) : t('serials.out')}</Text>,
            },
          ]}
        />
      </ListFrame>
    </VStack>
  );
}
