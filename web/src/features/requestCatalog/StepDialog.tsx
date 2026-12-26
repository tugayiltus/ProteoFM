import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useServiceChanges, type ServiceItem, type Step } from './catalog';

interface Props {
  step: Step;
  service: Pick<ServiceItem, 'id' | 'title' | 'version'>;
  onDone: () => void;
  /** Somebody else was faster. */
  onConflict?: () => void;
  onClose: () => void;
}

/** Asks once before a service is published, archived or brought back. After a refusal the reason stands on the page. */
export function StepDialog({ step, service, onDone, onConflict, onClose }: Props) {
  const { t } = useTranslation();
  const changes = useServiceChanges(service.id);
  const action = useMutation({
    mutationFn: () => changes[step](service.version),
    onSuccess: async () => {
      await changes.refresh();
      onDone();
      onClose();
    },
    // The page shows the newer state beside the refusal, so that the next try starts from there.
    onError: (error) => {
      if (isConflict(error)) {
        onConflict?.();
      }

      return changes.refresh();
    },
  });
  return (
    <>
      <ProblemBanner error={action.error} />
      <AlertDialog
        isOpen={!action.isError}
        onOpenChange={(isOpen) => !isOpen && onClose()}
        title={t(`requestCatalog.step.${step}.title`, { name: service.title })}
        description={t(`requestCatalog.step.${step}.question`)}
        actionLabel={t(`requestCatalog.step.${step}.action`)}
        actionVariant={step === 'archive' ? 'destructive' : 'primary'}
        cancelLabel={t('common.cancel')}
        isActionLoading={action.isPending}
        onAction={() => action.mutate()}
      />
    </>
  );
}
