import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { CostDialog } from './CostDialog';
import { usePlanChanges, type BudgetItem } from './rates';

/** A new plan for the same time. The plan before it stays in the history. */
export function ChangeBudgetDialog({ budget, onClose }: { budget: BudgetItem; onClose: () => void }) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const { changeBudget } = usePlanChanges();
  const form = useForm({
    initial: { amount: String(budget.amount), reason: '' },
    required: ['amount', 'reason'],
    submit: async ({ amount, reason }) => {
      numbers.check(['amount']);
      await changeBudget(budget.id, { amount: Number(amount), reason: reason.trim(), version: budget.version });
      onClose();
    },
  });
  return (
    <CostDialog title={t('budgets.change')} subtitle={budget.departmentName} form={form} onClose={onClose}>
      <NumberField label={t('budgets.planned')} field={form.field('amount')} numbers={numbers} units={budget.currency} />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </CostDialog>
  );
}
