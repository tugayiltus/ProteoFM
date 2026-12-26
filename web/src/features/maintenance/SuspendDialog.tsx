import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { usePlanChanges } from './usePlanChanges';

interface Props { id: string; title: string; version: number; onClose: () => void }

/** Stops new work of a plan for a while. The reason stands on its page, and open work stays open. */
export function SuspendDialog({ id, title, version, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const { suspend, refresh } = usePlanChanges(id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await suspend({ version, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('maintenance.suspend')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('maintenance.suspend')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('maintenance.suspendHelp')} />
      </form>
    </EditDialog>
  );
}
