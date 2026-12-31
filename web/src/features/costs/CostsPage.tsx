import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { DepartmentPicker } from '../assets/RecordPicker';
import { oneOf, type Entry } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { periodAddress, periodOf, withDay } from '../reports/period';
import { CostExport } from './CostExport';
import { CostLinks } from './CostLinks';
import { CostTable } from './CostTable';
import { CostTotals } from './CostTotals';
import { NewCostDialog } from './NewCostDialog';
import { COST_KINDS, COSTS_ADDRESS, useCosts, useCostSummary, type CostFilter } from './costs';

/** The code of a currency, as the server compares it. */
const CURRENCY = /^[A-Z]{3}$/;

/** The costs of the sites that the person may read. The filter stands in the address and counts for the lines, the sums and the file. */
export default function CostsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [isAdding, setIsAdding] = useState(false);
  const [department, setDepartment] = useState<Entry | null>(null);
  const kind = oneOf(COST_KINDS, address.text('kind'));
  const assetId = address.id('asset');
  const workOrderId = address.id('work');
  const period = periodOf((name) => (name === 'today' ? null : address.text(name)));
  const currency = CURRENCY.exec(address.text('currency') ?? '')?.[0] ?? null;
  const filter: CostFilter = {
    facilityId: address.id('site'), assetId, workOrderId, departmentId: address.id('department'), kind, currency, from: period.from, to: period.to,
  };
  // The sums of the rest of the filter name the currencies that there are.
  const { data: sums } = useCostSummary({ ...filter, currency: null });
  const currencies = [...new Set([...(sums?.totals ?? []).map((total) => total.currency), ...(currency ? [currency] : [])])].sort();
  const { data, error } = useCosts(filter, address.page);
  const day = (name: 'from' | 'to') => ({
    value: period[name] ?? '',
    onChange: (next: string) => address.changeAll(periodAddress(withDay(period, name, next || null))),
    isRequired: false,
  });
  return (
    <Page title={t('costs.title')}>
      <Text color="secondary">{t('costs.help')}</Text>
      <CostLinks />
      {isAllowedSomewhere(account, 'ManageCosts') && <HStack><Button label={t('costs.add')} onClick={() => setIsAdding(true)} /></HStack>}
      {(assetId ?? workOrderId) && (
        <HStack gap={2} wrap="wrap">
          <Text>{t(assetId ? 'costs.oneAsset' : 'costs.oneWork')}</Text>
          <Link href={COSTS_ADDRESS}>{t('purchases.showAll')}</Link>
        </HStack>
      )}
      {!error && <CostTotals filter={filter} />}
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewStockCosts']} />
            <Selector
              label={t('costs.kind')}
              value={kind}
              placeholder={t('costs.anyKind')}
              options={COST_KINDS.map((value) => ({ value, label: t(`costs.kinds.${value}`) }))}
              onChange={(value) => address.change('kind', value)}
              hasClear
            />
            <Selector
              label={t('parts.currency')}
              value={currency}
              placeholder={t('costs.anyCurrency')}
              options={currencies.map((value) => ({ value, label: value }))}
              onChange={(value) => address.change('currency', value)}
              hasClear
            />
            {isAllowedSomewhere(account, 'ViewTeams') && (
              <DepartmentPicker
                value={department}
                onChange={(next) => {
                  setDepartment(next);
                  address.change('department', next?.id ?? null);
                }}
                status={undefined}
              />
            )}
            <DayInput label={t('period.from')} input={day('from')} />
            <DayInput label={t('period.to')} input={day('to')} />
          </>
        )}
        none={t('costs.none')}
        error={error}
        data={data}
      >
        <CostExport filter={filter} />
        <CostTable label={t('costs.title')} costs={data?.items ?? []} />
      </ListFrame>
      {isAdding && <NewCostDialog onClose={() => setIsAdding(false)} />}
    </Page>
  );
}
