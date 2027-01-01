import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { UnsavedChanges } from '../../shell/UnsavedChanges';

const DIALOG_WIDTH = 560;

interface Props {
  title: string;
  label: string;
  secret: string;
  /** The owner forgets the secret here. It stands in no address, no store of the browser and no cache. */
  onClose: () => void;
}

/** Shows a key or a secret once. Escape does not close it, because the text would be lost by one wrong key. */
export function SecretDialog({ title, label, secret, onClose }: Props) {
  const { t } = useTranslation();
  const [copy, setCopy] = useState<'none' | 'copied' | 'refused'>('none');
  const copySecret = async () => {
    try {
      await navigator.clipboard.writeText(secret);
      setCopy('copied');
    } catch {
      // Without a secure connection or the permission the browser refuses. The page says so, and the text can still be selected.
      setCopy('refused');
    }
  };
  return (
    <Dialog isOpen onOpenChange={() => undefined} width={DIALOG_WIDTH} purpose="form">
      <UnsavedChanges isUnsaved />
      <Layout
        header={<DialogHeader title={title} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <Banner status="warning" container="card" title={t('integrations.secret.once')} description={t('integrations.secret.onceHelp')} />
              <TextInput label={label} value={secret} onChange={() => undefined} isReadOnly autoComplete="off" hasSpellCheck={false} />
              <HStack><Button label={t('integrations.secret.copy')} onClick={() => void copySecret()} /></HStack>
              {copy === 'copied' && <Done text={t('integrations.secret.copied')} />}
              {copy === 'refused' && <Banner role="alert" status="error" container="card" title={t('integrations.secret.notCopied')} />}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack hAlign="end"><Button label={t('integrations.secret.done')} variant="primary" onClick={onClose} /></HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
