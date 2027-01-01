import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ChannelForm } from './ChannelForm';
import { channelAddress, removalOf, useChannel, useChannelChanges, type ChannelDetails, type QuantityUnits } from './channels';

/** The unit stays, so the form needs no list of units. */
const NO_UNITS: readonly QuantityUnits[] = [];

function EditChannel({ details, onReload }: { details: ChannelDetails; onReload: () => Promise<unknown> }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the channel is read again behind the form.
  const [start] = useState(details);
  const { id } = start.channel;
  const { change } = useChannelChanges(id);
  return (
    <ChannelForm
      units={NO_UNITS}
      edited={start.channel}
      isRemoved={removalOf(start) !== null}
      onReload={onReload}
      onSave={async ({ name, expectedSeconds = null, isSubmeter, isActive }) => {
        await change({ version: start.version, name, expectedSeconds, isSubmeter, isActive });
        await navigate(channelAddress(id), { replace: true });
      }}
    />
  );
}

/** Changes a channel. Its meter, its source, its unit and its values stay. */
export default function EditChannelPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = useChannel(id);
  const [round, setRound] = useState(0);
  const reload = async () => {
    // When the reading fails, the entries stay, and the page says why.
    if ((await refetch()).isSuccess) {
      setRound((count) => count + 1);
    }
  };
  return (
    <Page title={t('channels.edit')} actions={<Link href={channelAddress(id)}>{t('channels.back')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <EditChannel key={`${id} ${round}`} details={data} onReload={reload} />}
    </Page>
  );
}
