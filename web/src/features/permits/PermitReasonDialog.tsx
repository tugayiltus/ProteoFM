import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { usePermitSteps, type PermitDetails } from './permits';

interface Props { permit: PermitDetails; step: 'Refuse' | 'Suspend'; onSaved: () => void; onClose: () => void }

/** Refuses a permit, or stops the work under it at once. The reason stands on the page of the permit from then on. */
export function PermitReasonDialog({ permit, step, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const [{ item, version }] = useState(permit);
  const { refuse, suspend, refresh } = usePermitSteps(item.id);
  const form = useForm({
    initial: { note: '' },
    required: ['note'],
    submit: async ({ note }) => {
      const body = { version, note: note.trim() };
      await (step === 'Refuse' ? refuse(body) : suspend(body));
      onSaved();
    },
  });
  return (
    <EditDialog
      title={t(`permits.actions.${step}`)}
      subtitle={item.workOrderTitle}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(`permits.actions.${step}`)}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('note')} label={t('approvals.reason')} description={t(`permits.reasonHelp.${step}`)} />
      </form>
    </EditDialog>
  );
}
