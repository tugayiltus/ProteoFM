import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { useLines } from '../purchasing/useLines';
import { ANNUAL_PLANS_ADDRESS, annualPlanAddress, useAnnualChanges } from './annual';
import { contentOf, requiredOf, sendPlan } from './planContent';
import { PlanLineFields } from './PlanLineFields';

/** A plan starts as a draft. It counts only after somebody has approved it. */
export default function NewPlanPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { addPlan } = useAnnualChanges();
  const numbers = useNumbers();
  const lines = useLines(1);
  const form = useForm<string>({
    initial: { year: '', currency: '' },
    required: ['year', 'currency', ...requiredOf(lines.lines)],
    submit: async (values) => {
      const { year, currency = '' } = values;
      // A repeat after a lost answer only confirms the plan. The list shows it then.
      let id: string | undefined;
      await sendPlan(numbers, lines, async () => {
        id = await addPlan({ year: Number(year), currency: currency.trim().toUpperCase(), lines: contentOf(values, lines.lines) });
      });
      await navigate(id ? annualPlanAddress(id) : ANNUAL_PLANS_ADDRESS, { replace: true });
    },
  });
  return (
    <Page title={t('annualBudgets.add')} actions={<Link href={ANNUAL_PLANS_ADDRESS}>{t('annualBudgets.title')}</Link>}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={form.error} />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('annualBudgets.plan')} help={t('annualBudgets.planHelp')}>
            <NumberField label={t('annualBudgets.year')} field={form.field('year')} numbers={numbers} isInteger />
            <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
          </SettingsGroup>
          <PlanLineFields form={form} numbers={numbers} lines={lines} />
          <HStack><Button type="submit" variant="primary" label={t('purchases.saveDraft')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </Page>
  );
}
