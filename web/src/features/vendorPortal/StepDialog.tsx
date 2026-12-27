import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { MomentField, VendorDialog } from '../vendors/VendorDialog';
import { useMoment } from '../vendors/useMoment';
import { usePortalChanges, type PortalJob } from './portal';

/** The steps that ask for more than one press. */
export type Step = 'Decline' | 'PlanArrival' | 'ReportProgress' | 'Submit';

/** Whether the step cannot go without a text. */
const NEEDS_TEXT = { Decline: true, PlanArrival: false, ReportProgress: true, Submit: false };

export function StepDialog({ step, job, onDone, onClose }: { step: Step; job: PortalJob; onDone: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const moment = useMoment(timeZone);
  const { report, refresh } = usePortalChanges(job.id);
  // A repeated try sends the same version, so that it counts once.
  const [version] = useState(job.version);
  const isPlan = step === 'PlanArrival';
  const form = useForm({
    initial: { text: '', plannedArrivalAt: '' },
    required: [...(isPlan ? ['plannedArrivalAt' as const] : []), ...(NEEDS_TEXT[step] ? ['text' as const] : [])],
    submit: async ({ text, plannedArrivalAt }) => {
      await report({
        step, text: text.trim() || null, plannedArrivalAt: isPlan ? moment.instantOf('plannedArrivalAt', plannedArrivalAt) : null, version,
      });
      onDone();
    },
  });
  return (
    <VendorDialog
      title={t(`portal.steps.${step}`)}
      subtitle={job.title}
      saveLabel={t(`portal.steps.${step}`)}
      form={form}
      refresh={refresh}
      onClose={onClose}
    >
      {isPlan && <MomentField label={t('vendorJobs.plannedArrival')} field={form.field('plannedArrivalAt')} moment={moment} />}
      <TextArea
        {...form.field('text')}
        label={t(step === 'Decline' ? 'approvals.reason' : 'portal.text')}
        description={t(`portal.stepHelp.${step}`)}
      />
    </VendorDialog>
  );
}
