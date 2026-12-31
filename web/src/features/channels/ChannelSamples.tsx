import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { HistoryPart } from '../measurements/HistoryPart';
import { useAmounts } from '../meters/useAmounts';
import { QUALITIES, useChannelSamples, type ChannelItem, type ChannelSample } from './channels';

const CELL_WIDTH = 150;
const EVERY = 'all';

/** The values as they came, the newest first. The filter stands in the address. */
export function ChannelSamples({ channel: { id, unit, meter } }: { channel: ChannelItem }) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const quality = oneOf(QUALITIES, address.text('quality')) ?? null;
  const { data, error } = useChannelSamples(id, quality, address.page);
  return (
    <HistoryPart
      title={t('channels.samples')}
      actions={(
        <Selector
          label={t('channels.quality')}
          value={quality ?? EVERY}
          options={[
            { value: EVERY, label: t('channels.anyQuality') },
            ...QUALITIES.map((value) => ({ value, label: t(`channels.qualities.${value}`) })),
          ]}
          onChange={(value) => address.change('quality', value === EVERY ? null : value)}
        />
      )}
      none={t('channels.noSamples')}
      data={data}
      error={error}
      page={address.page}
      onPage={(page) => address.change('page', page.toString())}
    >
      <Text type="supporting" color="secondary">{t('channels.kept')}</Text>
      <Table<ChannelSample & Record<string, unknown>>
        aria-label={t('channels.samples')}
        idKey="observedAt"
        data={data?.items ?? []}
        columns={[
          {
            key: 'observedAt', header: t('channels.measuredAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ observedAt, receivedAt }) => (
              <VStack gap={0}>
                <Text>{dateTime(observedAt)}</Text>
                <Text type="supporting" color="secondary">{t('channels.receivedAt', { time: dateTime(receivedAt) })}</Text>
              </VStack>
            ),
          },
          {
            key: 'value', header: t('meters.value'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ value }) => <Text>{amount(value, unit)}</Text>,
          },
          {
            key: 'meterValue', header: t('channels.atMeter'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ meterValue }) => <Text>{amount(meterValue, meter.unit)}</Text>,
          },
          {
            key: 'quality', header: t('channels.quality'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ quality: found }) => <Text>{t(`channels.qualities.${found}`)}</Text>,
          },
        ]}
      />
    </HistoryPart>
  );
}
