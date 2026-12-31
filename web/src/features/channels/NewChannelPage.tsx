import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { ChannelForm } from './ChannelForm';
import {
  channelAddress, CHANNELS_ADDRESS, removalOf, useChannel, usePlaceName, useQuantityUnits, useRefreshChannels, type ChannelDetails,
} from './channels';

/** The form for a channel. A sensor that left another machine brings what belongs to it. */
function NewChannel({ last }: { last?: ChannelDetails }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const placeName = usePlaceName();
  const refresh = useRefreshChannels();
  const { data, error } = useQuantityUnits();
  const removedAt = last && removalOf(last);
  if (last && !removedAt) {
    const isManual = last.channel.source === 'Manual';
    return (
      <Banner
        status="info"
        title={t(isManual ? 'problem.channel_no_sensor' : 'channels.notRemoved')}
        endContent={<Link href={channelAddress(last.channel.id)}>{last.channel.name}</Link>}
      />
    );
  }

  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {last && <Text>{t('channels.moveHelp', { place: placeName(last.channel.meter) })}</Text>}
      {data && (
        <ChannelForm
          units={data}
          {...(last && removedAt && { moved: { channel: last.channel, removedAt } })}
          onSave={async ({ isActive: _isNew, ...body }) => {
            // A second try after a lost answer is only confirmed, without the channel. The list shows it then.
            let next = CHANNELS_ADDRESS;
            await sendOnce(['channel', orgId, body], async (headers) => {
              const { channel } = await unwrap(api.POST('/api/v1/orgs/{orgId}/channels', { params: { path: { orgId } }, headers, body }));
              next = channelAddress(channel.id);
            });
            await refresh();
            await navigate(next, { replace: true });
          }}
        />
      )}
    </>
  );
}

/** Reads the channel that the sensor had before. */
function MovedSensor({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useChannel(id);
  if (!data) {
    return error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />;
  }

  return <NewChannel last={data} />;
}

/** Connects a machine, a gateway or the readings by hand to a meter. */
export default function NewChannelPage() {
  const { t } = useTranslation();
  const from = useAddressFilter().id('from');
  return (
    <Page title={t(from ? 'channels.move' : 'channels.new')} actions={<Link href={CHANNELS_ADDRESS}>{t('channels.all')}</Link>}>
      {from ? <MovedSensor key={from} id={from} /> : <NewChannel />}
    </Page>
  );
}
