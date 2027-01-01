import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { ChannelForm } from './ChannelForm';
import { channelAddress, CHANNELS_ADDRESS, useQuantityUnits, useRefreshChannels } from './channels';

/** Connects a machine, a gateway or the readings by hand to a meter. */
export default function NewChannelPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshChannels();
  const { data, error } = useQuantityUnits();
  return (
    <Page title={t('channels.new')} actions={<Link href={CHANNELS_ADDRESS}>{t('channels.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <ChannelForm
          units={data}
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
    </Page>
  );
}
