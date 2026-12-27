import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { placeName } from '../assets/assets';
import { useRoundSteps, type RoundPlace } from './rounds';

/** Goes on without cleaning a place. The reason tells the supervisor why, and the place comes back in a make-up round. */
export function LeaveOutDialog({ round, place: { stop }, onLeftOut, onClose }: {
  round: string; place: RoundPlace; onLeftOut: () => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const { refresh, leaveOut } = useRoundSteps(round);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await leaveOut(stop.id, reason.trim());
      onLeftOut();
    },
  });
  return (
    <EditDialog
      title={t('cleaningRounds.leaveOut')}
      subtitle={placeName(stop.path)}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('cleaningRounds.leaveOutHelp')} />
      </form>
    </EditDialog>
  );
}
