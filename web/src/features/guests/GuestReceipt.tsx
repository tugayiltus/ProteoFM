import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { CopyAddress } from '../joining/CopyAddress';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { statusAddress, type GuestReceipt as Receipt } from './guests';

/** The end of a request. Nobody can send the address of its state to the guest later, so it must be kept now. */
export function GuestReceipt({ receipt, onAnother }: { receipt: Receipt; onAnother: () => void }) {
  const { t } = useTranslation();
  const [isKept, setIsKept] = useState(false);
  const heading = useFocusOnVisit(1);
  const address = statusAddress(receipt.trackingKey);
  return (
    <VStack gap={4} hAlign="stretch">
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('guests.sent')}</Heading>
      <Text>{t('guests.keepAddress')}</Text>
      <CopyAddress label={t('guests.statusAddress')} address={new URL(address, window.location.origin).href} onCopied={() => setIsKept(true)} />
      <Link href={address}>{t('guests.openStatus')}</Link>
      {isKept
        ? <Button label={t('guests.another')} onClick={onAnother} />
        : <ConfirmButton label={t('guests.another')} question={t('guests.anotherQuestion')} onConfirm={() => Promise.resolve(onAnother())} />}
    </VStack>
  );
}
