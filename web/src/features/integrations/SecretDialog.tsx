import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { CopyButton } from '../../shell/CopyButton';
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
              <CopyButton text={secret} />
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
