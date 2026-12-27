import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { ProgramForm } from './ProgramForm';
import { programAddress, useProgram, useProgramChanges, type ProgramDetails } from './programs';

function EditProgram({ program, tree, onReload }: { program: ProgramDetails; tree: LocationItem[]; onReload: () => void }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the program is read again behind the form.
  const [start] = useState(program);
  const { change } = useProgramChanges();
  return (
    <ProgramForm
      tree={tree}
      edited={start}
      onReload={onReload}
      onSave={async (_site, terms, cleaning) => {
        await change(start.id, { version: start.program.version, terms, cleaning });
        await navigate(programAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes a program. A round that already exists keeps what it was made with. */
export default function EditProgramPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const [round, setRound] = useState(0);
  const { data, error, refetch } = useProgram(id);
  const tree = useLocationTree();
  const problem = error ?? tree.error;
  const reload = async () => {
    await refetch();
    setRound((count) => count + 1);
  };
  return (
    <Page
      title={data ? t('departments.editTitle', { name: data.program.item.name }) : t('cleaningPrograms.one')}
      actions={<Link href={programAddress(id)}>{t('cleaningPrograms.back')}</Link>}
    >
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && tree.data && <EditProgram key={`${id}/${round}`} program={data} tree={tree.data} onReload={() => void reload()} />}
    </Page>
  );
}
