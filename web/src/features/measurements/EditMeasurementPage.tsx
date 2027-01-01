import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { MeasurementForm } from './MeasurementForm';
import { measurementAddress, useMeasurement, useMeasurementChanges, type MeasurementDetails } from './measurements';

function EditMeasurement({ details, tree, onReload }: { details: MeasurementDetails; tree: LocationItem[]; onReload: () => Promise<unknown> }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the measurement is read again behind the form.
  const [start] = useState(details);
  const { id } = start.measurement;
  const { change } = useMeasurementChanges(id);
  return (
    <MeasurementForm
      tree={tree}
      edited={start}
      onReload={onReload}
      onSave={async ({ isActive, terms }) => {
        await change({ version: start.version, isActive, terms });
        await navigate(measurementAddress(id), { replace: true });
      }}
    />
  );
}

/** Changes a measurement. Its readings, its limits and its alarms stay. */
export default function EditMeasurementPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = useMeasurement(id);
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
    <Page title={t('measurements.edit')} actions={<Link href={measurementAddress(id)}>{t('measurements.back')}</Link>}>
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && tree.data && <EditMeasurement key={`${id} ${round}`} details={data} tree={tree.data} onReload={reload} />}
    </Page>
  );
}
