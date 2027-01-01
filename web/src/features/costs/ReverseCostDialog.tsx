import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { useMoney } from '../purchasing/useMoney';
import { CostDialog } from './CostDialog';
import { useCostChanges, type CostItem } from './costs';

/** Takes one line back. Nothing is deleted: a second line with the opposite amount says why. */
export function ReverseCostDialog({ cost, onClose }: { cost: CostItem; onClose: () => void }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const { reverse } = useCostChanges();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await reverse(cost.id, { reason: reason.trim() });
      onClose();
    },
  });
  return (
    <CostDialog
      title={t('costs.reverse')}
      subtitle={cost.description ?? undefined}
      saveLabel={t('costs.reverse')}
      isDestructive
      form={form}
      onClose={onClose}
    >
      <Text>{t('costs.reverseHelp', { amount: money(cost.amount, cost.currency) })}</Text>
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </CostDialog>
  );
}
