import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useObligationSteps, type ObligationItem, type ThresholdItem } from './environment';

interface Props { item: ObligationItem; threshold: ThresholdItem; onSaved: () => void; onClose: () => void }

/** Refuses a limit. The reason stands beside it from then on. */
export function RefuseThresholdDialog({ item, threshold: shown, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const [threshold] = useState(shown);
  const { refuseThreshold, refresh } = useObligationSteps(item.id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await refuseThreshold(threshold.id, { reason: reason.trim() });
      onSaved();
    },
  });
  return (
    <EditDialog
      title={t('environment.refuseLimit')}
      subtitle={t('environment.limitNumber', { number: threshold.number })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('environment.refuseLimit')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} />
      </form>
    </EditDialog>
  );
}
