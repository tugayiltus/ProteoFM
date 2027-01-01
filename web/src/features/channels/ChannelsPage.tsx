import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { PlaceLink } from '../measurements/MeasurementTable';
import { SiteFilter } from '../reports/SiteFilter';
import { ChannelState } from './ChannelState';
import { addressOfMeter, channelAddress, NEW_CHANNEL_ADDRESS, useChannels, type ChannelItem } from './channels';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 150;

/** The channels of the sites that the person sees: where the values of the meters come from. */
export default function ChannelsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const { data, error } = useChannels({ site: address.id('site'), page: address.page });
  return (
    <Page
      title={t('nav.channels')}
      actions={isAllowedSomewhere(account, 'ManageWorkOrders') && (
        <Button label={t('channels.new')} variant="primary" href={NEW_CHANNEL_ADDRESS} />
      )}
    >
      <ListFrame
        address={address}
        filters={<SiteFilter address={address} rights={['ViewAssets']} />}
        none={t('channels.none')}
        error={error}
        data={data}
      >
        <RecordTable<ChannelItem & Record<string, unknown>>
          aria-label={t('nav.channels')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, name, quantity }) => (
                <VStack gap={0}>
                  <Link href={channelAddress(id)}>{name}</Link>
                  <Text type="supporting" color="secondary">{t(`channels.quantities.${quantity}`)}</Text>
                </VStack>
              ),
            },
            {
              key: 'meter', header: t('meters.meter'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ meter, counts }) => (
                <VStack gap={0}>
                  <Link href={addressOfMeter(meter)}>{meter.name}</Link>
                  <Text type="supporting" color="secondary">{t(counts ? 'channels.counts' : 'channels.compares')}</Text>
                </VStack>
              ),
            },
            {
              key: 'place', header: t('measurements.place'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ meter }) => <PlaceLink asset={meter.asset} location={meter.location} />,
            },
            {
              key: 'source', header: t('channels.source'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ source, sourceSystem }) => (
                <VStack gap={0}>
                  <Text>{t(`channels.sources.${source}`)}</Text>
                  {sourceSystem && <Text type="supporting" color="secondary">{sourceSystem}</Text>}
                </VStack>
              ),
            },
            {
              key: 'unit', header: t('meters.unit'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ unit }) => <Text>{unit}</Text>,
            },
            {
              key: 'lastSampleAt', header: t('channels.lastValue'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ lastSampleAt }) => <Text>{lastSampleAt ? dateTime(lastSampleAt) : t('channels.noValue')}</Text>,
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (channel) => <HStack><ChannelState channel={channel} /></HStack>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
