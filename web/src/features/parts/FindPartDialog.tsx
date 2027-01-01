import { Spinner } from '@astryxdesign/core/Spinner';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { Camera } from '../labels/Camera';
import { StockDialog } from './StockFields';
import { partAddress, useFindPart } from './parts';

/** Opens the part with the scanned or typed code. The scan only finds the part: nothing is moved by it. */
export function FindPartDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const find = useFindPart();
  const open = async (code: string) => {
    const { id } = await find(code.trim());
    onClose();
    await navigate(partAddress(id));
  };
  const form = useForm({ initial: { code: '' }, required: ['code'], submit: ({ code }) => open(code) });
  const scan = useMutation({ mutationFn: open });
  return (
    <StockDialog title={t('parts.findByCode')} subtitle={t('parts.findByCodeHelp')} saveLabel={t('parts.open')} form={form} onClose={onClose}>
      <ProblemBanner error={scan.error} />
      {scan.isPending && <Spinner label={t('common.loading')} />}
      <Camera
        onText={(text) => {
          scan.mutate(text);
          return true;
        }}
      />
      <TextInput {...form.field('code')} label={t('parts.code')} />
    </StockDialog>
  );
}
