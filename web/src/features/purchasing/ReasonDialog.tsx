import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { PurchaseDialog } from './PurchaseDialog';

/** Asks why something is taken back. The reason stays with the record. */
export function ReasonDialog({ title, subtitle, help, send, onClose }: {
  title: string; subtitle?: string; help: string; send: (reason: string) => Promise<void>; onClose: () => void;
}) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await send(reason.trim());
      onClose();
    },
  });
  return (
    <PurchaseDialog title={title} subtitle={subtitle} saveLabel={title} isDestructive form={form} onClose={onClose}>
      <TextArea {...form.field('reason')} label={t('approvals.reason')} description={help} />
    </PurchaseDialog>
  );
}
