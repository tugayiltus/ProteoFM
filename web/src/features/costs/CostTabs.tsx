import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere, type Permission } from '../../api/session';
import { PlaceTabs } from '../../shell/PlaceTabs';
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

/** The ways between the pages of the costs that the person may open. */
export function CostTabs() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const places = PLACES.filter(({ permissions }) => permissions.every((permission) => isAllowedSomewhere(account, permission)))
    .map(({ address, name }) => ({ address, label: t(`${name}.title`) }));
  return <PlaceTabs label={t('costs.sections')} places={places} />;
}
