import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useOrgId } from '../assets/assets';
import { SuspendDialog } from './SuspendDialog';
import { FieldProblems } from './labels';
import { planAddress, readPlan, usePlan, useRefreshMaintenance, type PlanItem } from './maintenance';
import { usePlanChanges } from './usePlanChanges';

type Step = 'publish' | 'suspend' | 'resume';
type ChooseStep = (plan: PlanItem, step: Step) => void;
interface StepProps { plan: PlanItem; onClose: () => void }

const stepsOf = ({ state, hasDraft }: PlanItem): Step[] => [
  ...(hasDraft ? ['publish' as const] : []),
  ...(state === 'Active' ? ['suspend' as const] : []),
  ...(state === 'Suspended' ? ['resume' as const] : []),
];

/** What can be done with a plan without a look at its page. A plan without a step has no menu. */
export function PlanMenu({ plan, onChoose }: { plan: PlanItem; onChoose: ChooseStep }) {
  const { t } = useTranslation();
  const steps = stepsOf(plan);
  return steps.length > 0 && (
    <MoreMenu
      label={t('people.actionsFor', { name: plan.title })}
      items={steps.map((step) => ({ label: t(`maintenance.${step}`), onClick: () => onChoose(plan, step) }))}
    />
  );
}

/** A step that makes the plan create work. When the server refuses it, the page of the plan is the place to put it right. */
function WorkStep({ plan: { id, title, state }, step, onClose }: StepProps & { step: 'publish' | 'resume' }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const changes = usePlanChanges(id);
  const { mutate, error, isPending } = useMutation({
    mutationFn: async () => changes[step]({ version: (await readPlan(orgId, id)).version }),
    onSuccess: onClose,
  });
  const question = step === 'resume' ? 'resumeQuestion' : state === 'Draft' ? 'publishQuestion' : 'publishChangeQuestion';
  return (
    <EditDialog
      title={t(`maintenance.${step}`)}
      subtitle={title}
      error={error}
      isUnsaved={false}
      isSaving={isPending}
      saveLabel={t(`maintenance.${step}`)}
      onSave={() => mutate()}
      onReload={() => void changes.refresh()}
      onClose={onClose}
    >
      <FieldProblems error={error} />
      <Unconfirmed error={error} />
      <Text>{t(`maintenance.${question}`)}</Text>
      {error && <Link href={planAddress(id)}>{t('maintenance.back')}</Link>}
    </EditDialog>
  );
}

/** The dialog needs the version, which the list of the plans does not have. */
function Suspension({ plan: { id, title }, onClose }: StepProps) {
  const { t } = useTranslation();
  const refresh = useRefreshMaintenance();
  const { data, error } = usePlan(id);
  return data
    ? <SuspendDialog id={id} title={title} version={data.version} onClose={onClose} />
    : (
      <EditDialog
        title={t('maintenance.suspend')}
        subtitle={title}
        error={error}
        isUnsaved={false}
        isSaving={false}
        onReload={() => void refresh()}
        onClose={onClose}
      >
        {!error && <Spinner label={t('common.loading')} />}
      </EditDialog>
    );
}

/** Holds the open step outside of the table, because a plan can leave the filtered list while its step is being answered. */
export function PlanRowSteps({ children }: { children: (choose: ChooseStep) => ReactNode }) {
  const [chosen, setChosen] = useState<{ plan: PlanItem; step: Step } | null>(null);
  const close = () => setChosen(null);
  return (
    <>
      {children((plan, step) => setChosen({ plan, step }))}
      {chosen?.step === 'suspend' && <Suspension plan={chosen.plan} onClose={close} />}
      {chosen && chosen.step !== 'suspend' && <WorkStep plan={chosen.plan} step={chosen.step} onClose={close} />}
    </>
  );
}
