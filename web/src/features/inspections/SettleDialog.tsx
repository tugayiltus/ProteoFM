import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, placeName } from '../assets/assets';
import { OUTCOMES, useRoundSteps, type RoundCheckpoint } from './rounds';

/** Goes on without an inspection of a checkpoint. What was chosen decides whether it counts, so the dialog says that. */
export function SettleDialog({ round, checkpoint, onSettled, onClose }: {
  round: string; checkpoint: RoundCheckpoint; onSettled: () => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const { refresh, settle } = useRoundSteps(round);
  const form = useForm({
    initial: { outcome: '', reason: '' },
    required: ['outcome', 'reason'],
    submit: async ({ outcome, reason }) => {
      const chosen = oneOf(OUTCOMES, outcome);
      if (chosen) {
        await settle(checkpoint.id, { outcome: chosen, reason: reason.trim() });
        onSettled();
      }
    },
  });
  const { value, onChange, status, isRequired } = form.field('outcome');
  return (
    <EditDialog
      title={t('inspectionRounds.settle')}
      subtitle={placeName(checkpoint.path)}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <RadioList label={t('inspectionRounds.why')} value={value} onChange={onChange} isRequired={isRequired} {...(status && { status })}>
          {OUTCOMES.map((one) => (
            <RadioListItem key={one} value={one} label={t(`inspectionRounds.outcomes.${one}`)} description={t(`inspectionRounds.outcomeHelp.${one}`)} />
          ))}
        </RadioList>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} />
      </form>
    </EditDialog>
  );
}
