import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { editProcedureAddress, type ProcedureItem } from './procedures';
import { useProcedureChanges } from './useProcedureChanges';

export type Step = 'publish' | 'archive' | 'activate';

/** A manual behind the draft ended, and nobody has looked at its steps since. */
const needsReview = (error: unknown) => error instanceof ApiError && error.code === 'procedure.review_needed';

interface Props {
  step: Step;
  procedure: Pick<ProcedureItem, 'id' | 'title' | 'version'>;
  onDone?: () => void;
  /** Somebody else was faster. */
  onConflict?: () => void;
  /** Leads to the steps of a manual that ended. Without it a link opens the editor, where they stand. */
  onReview?: () => void;
  onClose: () => void;
}

/** Asks once before a procedure is published, archived or brought back. After a refusal the reason stands where the dialog was asked for. */
export function StepDialog({ step, procedure, onDone, onConflict, onReview, onClose }: Props) {
  const { t } = useTranslation();
  const changes = useProcedureChanges(procedure.id);
  const action = useMutation({
    mutationFn: () => changes[step](procedure.version),
    onSuccess: () => {
      onDone?.();
      onClose();
    },
    // The page shows the newer state beside the refusal, so that the next try starts from there.
    onError: (error) => {
      if (isConflict(error)) {
        onConflict?.();
        return changes.refresh();
      }

      return needsReview(error) ? changes.refresh() : undefined;
    },
  });
  const toReview = onReview
    ? <Button label={t('manualSteps.review.go')} onClick={() => { onClose(); onReview(); }} />
    : <Link href={editProcedureAddress(procedure.id)}>{t('manualSteps.review.go')}</Link>;
  return (
    <>
      <ProblemBanner error={action.error} endContent={needsReview(action.error) ? toReview : <Button label={t('common.close')} onClick={onClose} />} />
      <Unconfirmed error={action.error} />
      <AlertDialog
        isOpen={!action.isError}
        onOpenChange={(isOpen) => !isOpen && onClose()}
        title={t(`procedures.step.${step}.title`, { name: procedure.title })}
        description={t(`procedures.step.${step}.question`)}
        actionLabel={t(`procedures.step.${step}.action`)}
        actionVariant={step === 'archive' ? 'destructive' : 'primary'}
        cancelLabel={t('common.cancel')}
        isActionLoading={action.isPending}
        onAction={() => action.mutate()}
      />
    </>
  );
}
