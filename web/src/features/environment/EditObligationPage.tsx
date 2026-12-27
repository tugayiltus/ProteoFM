import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { ObligationForm } from './ObligationForm';
import { obligationAddress, useObligation, useObligationSteps, type ObligationItem } from './environment';

function EditObligation({ item, tree, onReload }: { item: ObligationItem; tree: LocationItem[]; onReload: () => void }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the obligation is read again behind the form.
  const [start] = useState(item);
  const { change } = useObligationSteps(start.id);
  return (
    <ObligationForm
      tree={tree}
      edited={start}
      onReload={onReload}
      onSave={async ({ name, source, responsibleId, teamId, endsOn }) => {
        await change({ version: start.version, name, source, responsibleId, teamId, endsOn });
        await navigate(obligationAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes what an obligation is called, who is responsible and when it ends. */
export default function EditObligationPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const [round, setRound] = useState(0);
  const { data, error, refetch } = useObligation(id);
  const tree = useLocationTree();
  const problem = error ?? tree.error;
  const reload = async () => {
    await refetch();
    setRound((count) => count + 1);
  };
  return (
    <Page
      title={data ? t('departments.editTitle', { name: data.item.name }) : t('environment.one')}
      actions={<Link href={obligationAddress(id)}>{t('environment.back')}</Link>}
    >
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && tree.data && <EditObligation key={`${id}/${round}`} item={data.item} tree={tree.data} onReload={() => void reload()} />}
    </Page>
  );
}
