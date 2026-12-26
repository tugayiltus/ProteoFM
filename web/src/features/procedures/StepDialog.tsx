import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { ProcedureItem } from './procedures';
import { useProcedureChanges } from './useProcedureChanges';

export type Step = 'publish' | 'archive' | 'activate';

interface Props {
  step: Step;
  procedure: Pick<ProcedureItem, 'id' | 'title' | 'version'>;
  onDone?: () => void;
  /** Somebody else was faster. */
  onConflict?: () => void;
  onClose: () => void;
}

/** Asks once before a procedure is published, archived or brought back. After a refusal the reason stands where the dialog was asked for. */
export function StepDialog({ step, procedure, onDone, onConflict, onClose }: Props) {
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
      if (!isConflict(error)) {
        return undefined;
      }

      onConflict?.();
      return changes.refresh();
    },
  });
  return (
    <>
      <ProblemBanner error={action.error} />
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
