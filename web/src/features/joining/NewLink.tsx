import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { CopyButton } from '../../shell/CopyButton';
import { Done } from '../../shell/Done';

const QR_SIZE = 200;

/** The server keeps only a hash of the code, so this is the one time that the link can be seen. */
export function NewLink({ created, help, onClose }: {
  /** A link for one person has no QR code. Then `help` says how to pass it on. */
  created: { address: string; qrCode?: string };
  /** What the link is good for, when it is more than a link to copy. */
  help?: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  return (
    <Card padding={4}>
      <VStack gap={4}>
        <Done text={t('join.newLink')} />
        {created.qrCode && <Text type="body">{t('join.newLinkHelp')}</Text>}
        {help && <Text type="body">{help}</Text>}
        <TextInput label={t('join.address')} value={created.address} onChange={() => undefined} isReadOnly />
        <CopyButton key={created.address} text={created.address} />
        {created.qrCode && (
          <img
            src={`data:image/svg+xml,${encodeURIComponent(created.qrCode)}`}
            alt={t('join.qrCode')}
            width={QR_SIZE}
            height={QR_SIZE}
          />
        )}
        <HStack><Button label={t('join.close')} onClick={onClose} /></HStack>
      </VStack>
    </Card>
  );
}
