import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere, type Permission } from '../../api/session';
import { PlaceTabs } from '../../shell/PlaceTabs';
import { useSignedIn } from '../../shell/useSignedIn';
import { COMPARISON_ADDRESS, OFFERS_ADDRESS, ORDERS_ADDRESS, PURCHASING_ADDRESS, QUEUES_ADDRESS } from './purchasing';

const PLACES: { address: string; name: 'orders' | 'requests' | 'queues' | 'comparison' | 'offers'; permissions: readonly Permission[] }[] = [
  { address: PURCHASING_ADDRESS, name: 'requests', permissions: ['RequestPurchases', 'ApprovePurchases'] },
  { address: ORDERS_ADDRESS, name: 'orders', permissions: ['ManagePurchases', 'ApprovePurchases', 'ReceiveStock'] },
  { address: COMPARISON_ADDRESS, name: 'comparison', permissions: ['ManagePurchases', 'ApprovePurchases'] },
  { address: OFFERS_ADDRESS, name: 'offers', permissions: ['ManagePurchases'] },
  { address: QUEUES_ADDRESS, name: 'queues', permissions: ['RequestPurchases', 'ApprovePurchases'] },
];

/** The ways between the pages of the purchases that the person may open. */
export function PurchasingTabs() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const places = PLACES.filter(({ permissions }) => permissions.some((permission) => isAllowedSomewhere(account, permission)))
    .map(({ address, name }) => ({ address, label: t(`purchases.${name}`) }));
  return <PlaceTabs label={t('purchases.sections')} places={places} />;
}
