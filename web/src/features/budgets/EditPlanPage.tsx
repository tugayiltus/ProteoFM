import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { isConflict } from '../../api/queries';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useNumbers } from '../parts/useNumbers';
import { useLines } from '../purchasing/useLines';
import { annualPlanAddress, draftOf, newestOf, useAnnualBudget, useAnnualChanges, useAnnualVersion, type AnnualBudget, type AnnualMonth } from './annual';
import { contentOf, foldedOf, lineValues, requiredOf, sendPlan } from './planContent';
import { PlanLineFields } from './PlanLineFields';

const versionsAddress = (id: string) => `${annualPlanAddress(id)}?tab=versions`;

function EditPlan({ budget, content, onNewest }: {
  budget: AnnualBudget; content: readonly AnnualMonth[];
  /** Reads the plan again and gives what it is now. */
  onNewest: () => Promise<AnnualBudget | undefined>;
}) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  // What the person started from. A newer state must not take its place while somebody types.
  const [start] = useState(() => ({ budget, amounts: foldedOf(content) }));
  const [version, setVersion] = useState(budget.version);
  const { writeDraft } = useAnnualChanges();
  const numbers = useNumbers();
  const lines = useLines(start.amounts.length);
  const draft = draftOf(start.budget);
  // The first version needs no reason. Each later one changes what somebody has approved.
  const needsReason = draft?.number !== 1;
  const form = useForm<string>({
    initial: Object.assign({ reason: draft?.reason ?? '' }, ...start.amounts.map((amount, index) => lineValues(`line${index}`, amount))) as Record<string, string>,
    required: [...requiredOf(lines.lines), ...(needsReason ? ['reason'] : [])],
    submit: async (values) => {
      await sendPlan(numbers, lines, () => writeDraft(start.budget.id, {
        lines: contentOf(values, lines.lines), version, reason: values['reason']?.trim() || null,
      }));
      await navigate(versionsAddress(start.budget.id), { replace: true });
    },
  });
  const hasOtherLines = !form.isPending && lines.lines.length !== start.amounts.length;
  const takeNewest = async () => {
    const newest = await onNewest();
    if (newest) {
      setVersion(newest.version);
      form.reset();
    }
  };
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved || hasOtherLines} />
      <ProblemBanner
        error={form.error}
        endContent={isConflict(form.error) ? <Button label={t('annualBudgets.keepEntries')} onClick={() => void takeNewest()} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      {version !== start.budget.version && !form.error && (
        <Banner
          status="warning" title={t('annualBudgets.kept')} description={t('annualBudgets.keptHelp')}
          endContent={<Link href={versionsAddress(start.budget.id)} isExternalLink>{t('annualBudgets.planTabs.versions')}</Link>}
        />
      )}
      {!draft && <Banner status="info" title={t('annualBudgets.startsVersion')} description={t('annualBudgets.startsVersionHelp')} />}
      <form {...form.formProps}>
        <VStack gap={6}>
          <PlanLineFields form={form} numbers={numbers} lines={lines} />
          {needsReason && (
            <SettingsGroup title={t('approvals.reason')} help={t('annualBudgets.reasonHelp')}>
              <TextArea {...form.field('reason')} label={t('approvals.reason')} />
            </SettingsGroup>
          )}
          <HStack><Button type="submit" variant="primary" label={t('purchases.saveDraft')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </>
  );
}

/** Changes the draft of a plan. An approved version stays as it is and goes on counting until the new one is approved. */
export default function EditPlanPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const budget = useAnnualBudget(id);
  const [first, setFirst] = useState<{ id: string; number: number } | null>(null);
  const newest = budget.data && newestOf(budget.data);
  // Once open, the form keeps its start, also when saving makes a new version.
  if (newest && first?.id !== id) {
    setFirst({ id, number: newest.number });
  }
  const content = useAnnualVersion(id, first?.id === id ? first.number : 0);
  const [isOpen, setOpen] = useState(false);
  // An older answer may still stand in the memory of the browser. Nobody types into that.
  if (!isOpen && budget.data && content.data && !budget.isFetching && !content.isFetching) {
    setOpen(true);
  }
  const error = budget.error ?? content.error;
  const title = budget.data
    ? t('annualBudgets.editOf', { year: budget.data.year, currency: budget.data.currency })
    : t('annualBudgets.plan');
  return (
    <Page title={title} actions={<Link href={versionsAddress(id)}>{t('annualBudgets.backToPlan')}</Link>}>
      <ProblemBanner error={error} />
      {!isOpen && !error && <Spinner label={t('common.loading')} />}
      {isOpen && budget.data && content.data && (
        <EditPlan key={id} budget={budget.data} content={content.data.lines} onNewest={async () => (await budget.refetch()).data} />
      )}
    </Page>
  );
}
