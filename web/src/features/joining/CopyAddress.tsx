import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { CopyButton } from '../../shell/CopyButton';

/** An address to keep or to pass on, with a button that copies it. */
export function CopyAddress({ label, address, onCopied }: { label: string; address: string; onCopied?: () => void }) {
  const { t } = useTranslation();
  return (
    <VStack gap={2}>
      <TextInput label={label} value={address} onChange={() => undefined} isReadOnly />
      <CopyButton text={address} label={t('join.copyAddress')} onCopied={onCopied} />
    </VStack>
  );
}
