import { Link } from '@astryxdesign/core/Link';
import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { isAllowedSomewhere, type Permission } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { COMPARISON_ADDRESS, OFFERS_ADDRESS, ORDERS_ADDRESS, PURCHASING_ADDRESS, QUEUES_ADDRESS } from './purchasing';

const PLACES: { address: string; name: 'orders' | 'requests' | 'queues' | 'comparison' | 'offers'; permissions: readonly Permission[] }[] = [
  { address: PURCHASING_ADDRESS, name: 'requests', permissions: ['RequestPurchases', 'ApprovePurchases'] },
  { address: ORDERS_ADDRESS, name: 'orders', permissions: ['ManagePurchases', 'ApprovePurchases', 'ReceiveStock'] },
  { address: COMPARISON_ADDRESS, name: 'comparison', permissions: ['ManagePurchases', 'ApprovePurchases'] },
  { address: OFFERS_ADDRESS, name: 'offers', permissions: ['ManagePurchases'] },
  { address: QUEUES_ADDRESS, name: 'queues', permissions: ['RequestPurchases', 'ApprovePurchases'] },
];

/** The other places of the purchases that the person may open. */
export function PurchasingLinks() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { pathname } = useLocation();
  return (
    <HStack gap={4} wrap="wrap">
      {PLACES.filter(({ address, permissions }) => address !== pathname && permissions.some((permission) => isAllowedSomewhere(account, permission)))
        .map(({ address, name }) => <Link key={address} href={address}>{t(`purchases.${name}`)}</Link>)}
    </HStack>
  );
}
