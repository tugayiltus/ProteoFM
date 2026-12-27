import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';

interface Props {
  place: string;
  /** Who reads the reason, and what becomes of the place. */
  help: string;
  leaveOut: (reason: string) => Promise<unknown>;
  onLeftOut: () => void;
  onReload: () => void;
  onClose: () => void;
}

/** Goes on without a place of a round. The reason tells the supervisor why. */
export function LeaveOutDialog({ place, help, leaveOut, onLeftOut, onReload, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await leaveOut(reason.trim());
      onLeftOut();
    },
  });
  return (
    <EditDialog
      title={t('cleaningRounds.leaveOut')}
      subtitle={place}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={onReload}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={help} />
      </form>
    </EditDialog>
  );
}
