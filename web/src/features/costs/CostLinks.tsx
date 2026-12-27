import { Link } from '@astryxdesign/core/Link';
import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { isAllowedSomewhere, type Permission } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { COSTS_ADDRESS } from './costs';
import { BUDGETS_ADDRESS, RATES_ADDRESS } from './rates';

const PLACES: { address: string; name: 'costs' | 'budgets' | 'rates'; permission: Permission }[] = [
  { address: COSTS_ADDRESS, name: 'costs', permission: 'ViewStockCosts' },
  { address: BUDGETS_ADDRESS, name: 'budgets', permission: 'ViewStockCosts' },
  { address: RATES_ADDRESS, name: 'rates', permission: 'ManageCosts' },
];

/** The other places of the costs that the person may open. */
export function CostLinks() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { pathname } = useLocation();
  return (
    <HStack gap={4} wrap="wrap">
      {PLACES.filter(({ address, permission }) => address !== pathname && isAllowedSomewhere(account, permission))
        .map(({ address, name }) => <Link key={address} href={address}>{t(`${name}.title`)}</Link>)}
    </HStack>
  );
}
