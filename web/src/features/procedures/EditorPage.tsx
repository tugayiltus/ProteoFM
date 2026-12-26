import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { DraftEditor } from './DraftEditor';
import { canWriteProcedures, procedureAddress, useDraft, useProcedure } from './procedures';

/** Writes the draft of a procedure. Only somebody who may write procedures gets here, and an archived one stays as it is. */
export default function EditorPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const canWrite = canWriteProcedures(useSignedIn());
  const procedure = useProcedure(id);
  const isOpen = canWrite && procedure.data?.isActive === true;
  const draft = useDraft(id, isOpen);
  if (procedure.data && draft.data && isOpen) {
    return <DraftEditor key={id} procedure={procedure.data} draft={draft.data} />;
  }

  const error = procedure.error ?? draft.error;
  const isClosed = procedure.data !== undefined && !isOpen;
  return (
    <Page title={t('procedures.editDraft')}>
      <ProblemBanner error={error} />
      {isClosed && (
        <Banner
          status="info"
          container="card"
          title={t(canWrite ? 'problem.procedure_archived' : 'problem.auth_forbidden')}
          endContent={<Link href={procedureAddress(id)}>{t('procedures.toProcedure')}</Link>}
        />
      )}
      {!error && !isClosed && <Spinner label={t('common.loading')} />}
    </Page>
  );
}
