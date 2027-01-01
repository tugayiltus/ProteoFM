import { Button } from '@astryxdesign/core/Button';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { useMoney } from '../purchasing/useMoney';
import { ChangeBudgetDialog } from './ChangeBudgetDialog';
import type { BudgetItem } from './rates';

/** The narrowest columns, in pixels. */
const NAME_WIDTH = 200;
const AMOUNT_WIDTH = 170;

/** The plans before the present one, each with the reason why it was changed. */
function Planned({ budget: { amount, currency, versions } }: { budget: BudgetItem }) {
  const { t } = useTranslation();
  const { date } = useDates();
  const { money } = useMoney();
  return (
    <VStack gap={1}>
      <Text>{money(amount, currency)}</Text>
      {versions.length > 1 && (
        <Collapsible trigger={t('budgets.history')} defaultIsOpen={false}>
          <VStack gap={1}>
            {versions.map((version) => (
              <Text key={version.number} color="secondary">
                {[`${version.number}.`, money(version.amount, currency), date(version.createdAt), version.reason].filter(Boolean).join(' ')}
              </Text>
            ))}
          </VStack>
        </Collapsible>
      )}
    </VStack>
  );
}

/** Budgets with the real spending. The server counts both; what is left stays open where labour is left out. */
export function BudgetTable({ budgets }: { budgets: readonly BudgetItem[] }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: tree } = useLocationTree();
  const { day } = useDates();
  const { money } = useMoney();
  const [changed, setChanged] = useState<BudgetItem | null>(null);
  const canChange = ({ facilityId }: BudgetItem) => isAllowedIn(account, 'ManageCosts', facilityId);
  return (
    <>
      <RecordTable<BudgetItem & Record<string, unknown>>
        aria-label={t('budgets.title')}
        data={[...budgets]}
        idKey="id"
        columns={[
          {
            key: 'departmentName',
            header: t('departments.department'),
            width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: ({ departmentName, facilityId, startsOn, endsOn }) => (
              <VStack gap={1}>
                <Text>{departmentName}</Text>
                <Text color="secondary">{tree?.find(({ id }) => id === facilityId)?.name}</Text>
                <Text color="secondary">{t('period.span', { from: day(startsOn), to: day(endsOn) })}</Text>
              </VStack>
            ),
          },
          {
            key: 'amount',
            header: t('budgets.planned'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: (budget) => <Planned budget={budget} />,
          },
          {
            key: 'actual',
            header: t('budgets.actual'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ actual, currency, isWithoutLabour, hasOtherCurrencies }) => (
              <VStack gap={1}>
                <Text>{money(actual, currency)}</Text>
                {isWithoutLabour && <Text color="secondary">{t('costs.partTotal')}</Text>}
                {hasOtherCurrencies && <Text color="secondary">{t('budgets.otherCurrencies')}</Text>}
              </VStack>
            ),
          },
          {
            key: 'left',
            header: t('budgets.left'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ left, currency }) => (left === null
              ? <Text color="secondary">{t('budgets.leftUnknown')}</Text>
              : (
                <VStack gap={1}>
                  <Text weight="semibold">{money(left, currency)}</Text>
                  {left < 0 && <Text>{t('budgets.over')}</Text>}
                </VStack>
              )),
          },
          ...(budgets.some(canChange) ? [{
            key: 'actions',
            header: t('members.actions'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: (budget: BudgetItem) => canChange(budget) && (
              <Button label={t('budgets.changeOne', { name: budget.departmentName })} size="sm" onClick={() => setChanged(budget)}>{t('rowActions.change')}</Button>
            ),
          }] : []),
        ]}
      />
      {changed && <ChangeBudgetDialog budget={changed} onClose={() => setChanged(null)} />}
    </>
  );
}
