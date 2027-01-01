import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';

/** An address to keep or to pass on, with a button that copies it. */
export function CopyAddress({ label, address, onCopied }: { label: string; address: string; onCopied?: () => void }) {
  const { t } = useTranslation();
  const [copy, setCopy] = useState<'none' | 'copied' | 'refused'>('none');
  const copyAddress = async () => {
    try {
      await navigator.clipboard.writeText(address);
      setCopy('copied');
      onCopied?.();
    } catch {
      // Without a secure connection or the permission the browser refuses. The page says so, and the text can still be selected.
      setCopy('refused');
    }
  };
  return (
    <VStack gap={2}>
      <TextInput label={label} value={address} onChange={() => undefined} isReadOnly />
      <HStack><Button label={t('join.copyAddress')} onClick={() => void copyAddress()} /></HStack>
      {copy === 'copied' && <Done text={t('join.addressCopied')} />}
      {copy === 'refused' && <Banner role="alert" status="error" container="card" title={t('join.addressNotCopied')} />}
    </VStack>
  );
}
