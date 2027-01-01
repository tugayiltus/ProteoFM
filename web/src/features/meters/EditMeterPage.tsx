import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { MeterForm } from './MeterForm';
import { meterAddress, useMeter, useMeterChanges, type MeterDetails } from './meters';

function EditMeter({ meter, tree, onReload }: { meter: MeterDetails; tree: LocationItem[]; onReload: () => Promise<unknown> }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the meter is read again behind the form.
  const [start] = useState(meter);
  const { id } = start.meter;
  const { change } = useMeterChanges(id);
  return (
    <MeterForm
      tree={tree}
      edited={start}
      onReload={onReload}
      onSave={async ({ isActive, terms }) => {
        await change({ version: start.version, isActive, terms });
        await navigate(meterAddress(id), { replace: true });
      }}
    />
  );
}

/** Changes a meter. Its readings and its rules stay. */
export default function EditMeterPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = useMeter(id);
  const tree = useLocationTree();
  const [round, setRound] = useState(0);
  const problem = error ?? tree.error;
  const reload = async () => {
    // When the reading fails, the entries stay, and the page says why.
    if ((await refetch()).isSuccess) {
      setRound((count) => count + 1);
    }
  };
  return (
    <Page title={t('meters.edit')} actions={<Link href={meterAddress(id)}>{t('meters.back')}</Link>}>
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && tree.data && <EditMeter key={`${id} ${round}`} meter={data} tree={tree.data} onReload={reload} />}
    </Page>
  );
}
