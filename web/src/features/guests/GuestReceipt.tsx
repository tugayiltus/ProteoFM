import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { statusAddress, type GuestReceipt as Receipt } from './guests';

/** The end of a request. Nobody can send the address of its state to the guest later, so it must be kept now. */
export function GuestReceipt({ receipt, onAnother }: { receipt: Receipt; onAnother: () => void }) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(1);
  const address = statusAddress(receipt.trackingKey);
  return (
    <VStack gap={4} hAlign="stretch">
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('guests.sent')}</Heading>
      <Text>{t('guests.keepAddress')}</Text>
      <TextInput
        label={t('guests.statusAddress')} value={new URL(address, window.location.origin).href} onChange={() => undefined} isReadOnly
      />
      <Link href={address}>{t('guests.openStatus')}</Link>
      <Button label={t('guests.another')} onClick={onAnother} />
    </VStack>
  );
}
