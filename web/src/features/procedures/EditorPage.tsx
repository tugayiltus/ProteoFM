import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import type { WorkName } from '../../keptWork';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { ClosedNote, type Closed } from './ClosedNote';
import { DraftEditor } from './DraftEditor';
import type { Definition } from './definition';
import { textOf } from './differences';
import { draftName, readKeptDraft, type KeptDraft } from './keptDraft';
import { canWriteProcedures, useDraft, useProcedure, type ProcedureDraft } from './procedures';

/** Writes the draft of a procedure. Only somebody who may write procedures gets here, and an archived one stays as it is. */
export default function EditorPage() {
  const { id = '' } = useParams();
  const { organization, user } = useSignedIn();
  // Another person never takes over an open editor.
  return <Editor key={`${organization.id} ${user.id} ${id}`} id={id} name={draftName(organization.id, user.id, id)} />;
}

interface Start {
  draft: ProcedureDraft;
  /** Unsaved changes of an earlier visit, until the person has decided about them. */
  kept: KeptDraft | null;
  restored: Definition | null;
}

/** Unsaved changes that say the same as the saved draft are nothing to ask about. */
const startFrom = (draft: ProcedureDraft, kept: KeptDraft | null): Start => (
  { draft, kept: kept && textOf(kept.definition) !== textOf(draft.definition) ? kept : null, restored: null }
);

function Editor({ id, name }: { id: string; name: WorkName }) {
  const { t } = useTranslation();
  const canWrite = canWriteProcedures(useSignedIn());
  const procedure = useProcedure(id);
  // Once it is open, the editor stays: closing it would throw away what is not saved.
  const [start, setStart] = useState<Start | null>(null);
  const isOpen = canWrite && procedure.data?.isActive === true;
  const draft = useDraft(id, isOpen && !start);
  // A draft from an earlier visit can be old. Only a fresh one is the start.
  if (!start && isOpen && draft.isSuccess && draft.isFetchedAfterMount && !draft.isFetching) {
    setStart(startFrom(draft.data, readKeptDraft(name)));
  }

  const closedReason = (): Closed | null => {
    if (!procedure.data || isOpen) {
      return null;
    }

    return canWrite ? 'archived' : 'forbidden';
  };
  const closed = closedReason();
  if (procedure.data && start && !start.kept) {
    return <DraftEditor procedure={procedure.data} draft={start.draft} restored={start.restored} name={name} closed={closed} />;
  }

  /** The changes go on from the draft that they started from. When it is no longer the saved one, saving shows the conflict. */
  const restore = ({ version, base, definition }: KeptDraft, { faults }: ProcedureDraft) => {
    setStart({ draft: { version, definition: base, faults }, kept: null, restored: definition });
  };

  const error = procedure.error ?? draft.error;
  return (
    <Page title={t('procedures.editDraft')}>
      <ProblemBanner error={error} />
      {closed && <ClosedNote closed={closed} procedureId={id} />}
      {start?.kept && !closed && (
        <KeptQuestion onRestore={() => start.kept && restore(start.kept, start.draft)} onDiscard={() => setStart({ ...start, kept: null })} />
      )}
      {!error && !closed && !start && <Spinner label={t('common.loading')} />}
    </Page>
  );
}

function KeptQuestion({ onRestore, onDiscard }: { onRestore: () => void; onDiscard: () => void }) {
  const { t } = useTranslation();
  return (
    <Banner
      status="warning"
      container="card"
      title={t('procedures.kept.title')}
      description={t('procedures.kept.text')}
      endContent={(
        <HStack gap={2} wrap="wrap">
          <Button label={t('procedures.kept.restore')} variant="primary" onClick={onRestore} />
          <ConfirmButton
            label={t('procedures.kept.discard')}
            question={t('procedures.kept.question')}
            onConfirm={() => {
              onDiscard();
              return Promise.resolve();
            }}
          />
        </HStack>
      )}
    />
  );
}
