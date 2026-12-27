import { Button } from '@astryxdesign/core/Button';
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
import type { Entry } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { BudgetTable } from './BudgetTable';
import { CostLinks } from './CostLinks';
import { NewBudgetDialog } from './NewBudgetDialog';
import { useBudgets } from './rates';

/** The planned money of the departments beside what they have spent. */
export default function BudgetsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [isAdding, setIsAdding] = useState(false);
  const [department, setDepartment] = useState<Entry | null>(null);
  const on = address.text('on');
  const canSeeDepartments = isAllowedSomewhere(account, 'ViewTeams');
  const { data, error } = useBudgets({ facilityId: address.id('site'), departmentId: address.id('department'), on }, address.page);
  return (
    <Page title={t('budgets.title')}>
      <Text color="secondary">{t('budgets.help')}</Text>
      <CostLinks />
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
    </Page>
  );
}
