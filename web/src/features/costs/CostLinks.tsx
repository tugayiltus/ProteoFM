import { Link } from '@astryxdesign/core/Link';
import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { isAllowedSomewhere, type Permission } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { COSTS_ADDRESS } from './costs';
import { LEDGER_ADDRESS } from './ledger';
import { BUDGETS_ADDRESS, RATES_ADDRESS, SCENARIO_ADDRESS } from './rates';

const PLACES: { address: string; name: 'costs' | 'budgets' | 'budgetScenario' | 'rates' | 'ledger'; permissions: Permission[] }[] = [
  { address: COSTS_ADDRESS, name: 'costs', permissions: ['ViewStockCosts'] },
  { address: BUDGETS_ADDRESS, name: 'budgets', permissions: ['ViewStockCosts'] },
  { address: SCENARIO_ADDRESS, name: 'budgetScenario', permissions: ['ManageWorkOrders', 'ViewStockCosts'] },
  { address: RATES_ADDRESS, name: 'rates', permissions: ['ManageCosts'] },
  { address: LEDGER_ADDRESS, name: 'ledger', permissions: ['ViewStockCosts'] },
];

/** The other places of the costs that the person may open. */
export function CostLinks() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { pathname } = useLocation();
  return (
    <HStack gap={4} wrap="wrap">
      {PLACES.filter(({ address, permissions }) => address !== pathname && permissions.every((permission) => isAllowedSomewhere(account, permission)))
        .map(({ address, name }) => <Link key={address} href={address}>{t(`${name}.title`)}</Link>)}
    </HStack>
  );
}
