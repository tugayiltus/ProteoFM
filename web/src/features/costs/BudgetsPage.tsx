import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { DepartmentPicker } from '../assets/RecordPicker';
import { oneOf, type Entry } from '../assets/assets';
import { PlanList } from '../budgets/PlanList';
import { SiteFilter } from '../reports/SiteFilter';
import { BudgetTable } from './BudgetTable';
import { CostLinks } from './CostLinks';
import { NewBudgetDialog } from './NewBudgetDialog';
import { useBudgets } from './rates';

const TABS = ['departments', 'annual'] as const;

/** The planned money of the departments beside what they have spent. */
function DepartmentBudgets() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [isAdding, setIsAdding] = useState(false);
  const [department, setDepartment] = useState<Entry | null>(null);
  const on = address.text('on');
  const canSeeDepartments = isAllowedSomewhere(account, 'ViewTeams');
  const { data, error } = useBudgets({ facilityId: address.id('site'), departmentId: address.id('department'), on }, address.page);
  return (
    <VStack gap={6}>
      <Text color="secondary">{t('budgets.help')}</Text>
      {canSeeDepartments && isAllowedSomewhere(account, 'ManageCosts') && (
        <HStack><Button label={t('budgets.add')} onClick={() => setIsAdding(true)} /></HStack>
      )}
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewStockCosts']} />
            {canSeeDepartments && (
              <DepartmentPicker
                value={department}
                onChange={(next) => {
                  setDepartment(next);
                  address.change('department', next?.id ?? null);
                }}
                status={undefined}
              />
            )}
            <DayInput
              label={t('budgets.on')}
              input={{ value: on ?? '', onChange: (next) => address.change('on', next || null), isRequired: false }}
            />
          </>
        )}
        none={t('budgets.none')}
        error={error}
        data={data}
      >
        <BudgetTable budgets={data?.items ?? []} />
      </ListFrame>
      {isAdding && <NewBudgetDialog onClose={() => setIsAdding(false)} />}
    </VStack>
  );
}

/** The budgets of the departments, and beside them the plans of a year. */
export default function BudgetsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const panelId = useId();
  const tab = oneOf(TABS, address.text('tab')) ?? 'departments';
  return (
    <Page title={t('budgets.title')}>
      <CostLinks />
      <TabList
        role="tablist"
        aria-label={t('annualBudgets.sections')}
        value={tab}
        onChange={(value) => address.changeAll({ tab: value, department: null, on: null, year: null })}
        hasDivider
      >
        {TABS.map((value) => <Tab key={value} value={value} label={t(`annualBudgets.tabs.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} role="tabpanel" aria-label={t(`annualBudgets.tabs.${tab}`)}>
        {tab === 'departments' ? <DepartmentBudgets /> : <PlanList />}
      </VStack>
    </Page>
  );
}
