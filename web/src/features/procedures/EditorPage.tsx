import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { ClosedNote, type Closed } from './ClosedNote';
import { DraftEditor } from './DraftEditor';
import { canWriteProcedures, useDraft, useProcedure, type ProcedureDraft } from './procedures';

/** Writes the draft of a procedure. Only somebody who may write procedures gets here, and an archived one stays as it is. */
export default function EditorPage() {
  const { id = '' } = useParams();
  const { organization, user } = useSignedIn();
  return <Editor key={`${organization.id} ${user.id} ${id}`} id={id} />;
}

function Editor({ id }: { id: string }) {
  const { t } = useTranslation();
  const canWrite = canWriteProcedures(useSignedIn());
  const procedure = useProcedure(id);
  // Once it is open, the editor stays: closing it would throw away what is not saved.
  const [start, setStart] = useState<ProcedureDraft | null>(null);
  const isOpen = canWrite && procedure.data?.isActive === true;
  const draft = useDraft(id, isOpen && !start);
  // A draft from an earlier visit can be old. Only a fresh one is the start.
  if (!start && isOpen && draft.isSuccess && draft.isFetchedAfterMount && !draft.isFetching) {
    setStart(draft.data);
  }

  const closedReason = (): Closed | null => {
    if (!procedure.data || isOpen) {
      return null;
    }

    return canWrite ? 'archived' : 'forbidden';
  };
  const closed = closedReason();
  if (procedure.data && start) {
    return <DraftEditor procedure={procedure.data} draft={start} closed={closed} />;
  }

  const error = procedure.error ?? draft.error;
  return (
    <Page title={t('procedures.editDraft')}>
      <ProblemBanner error={error} />
      {closed && <ClosedNote closed={closed} procedureId={id} />}
      {!error && !closed && <Spinner label={t('common.loading')} />}
    </Page>
  );
}
