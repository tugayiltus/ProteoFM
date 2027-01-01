import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { useMoney } from '../purchasing/useMoney';
import { SiteFilter } from '../reports/SiteFilter';
import { annualPlanAddress, approvedOf, draftOf, NEW_ANNUAL_PLAN_ADDRESS, STATE_COLORS, useAnnualBudgets, type AnnualBudget } from './annual';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const YEAR_WIDTH = 100;
const CELL_WIDTH = 170;
/** A year as the server takes it. Anything else in the address is left out. */
const YEAR = /^2\d{3}$/;

/** What counts now, and beside it that somebody writes a change. */
function States({ of }: { of: AnnualBudget }) {
  const { t } = useTranslation();
  return (
    <HStack gap={1} wrap="wrap">
      {[approvedOf(of), draftOf(of)].map((version) => version && (
        <Badge key={version.number} variant={STATE_COLORS[version.state]} label={t(`annualBudgets.state.${version.state}`)} />
      ))}
    </HStack>
  );
}

function Planned({ of }: { of: AnnualBudget }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const { planned, currency } = of;
  if (planned !== null) {
    return <Text>{money(planned, currency)}</Text>;
  }

  const draft = draftOf(of);
  return (
    <VStack gap={1}>
      {draft && <Text>{money(draft.planned, currency)}</Text>}
      <Text color="secondary">{t('annualBudgets.notApproved')}</Text>
    </VStack>
  );
}

/** The plans of a year. Each has its own currency, so nothing is added up over them. */
export function PlanList() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data: tree } = useLocationTree();
  const text = address.text('year');
  const year = text && YEAR.test(text) ? Number(text) : null;
  const { data, error } = useAnnualBudgets({ year, facilityId: address.id('site') }, address.page);
  const nameOf = (facilityId: string) => tree?.find(({ id }) => id === facilityId)?.name;
  return (
    <VStack gap={6}>
      <Text color="secondary">{t('annualBudgets.help')}</Text>
      {isAllowedSomewhere(account, 'ManageCosts') && (
        <HStack><Button label={t('annualBudgets.add')} href={NEW_ANNUAL_PLAN_ADDRESS} /></HStack>
      )}
      <ListFrame
        address={address}
        filters={(
          <>
            <NumberInput
              label={t('annualBudgets.year')}
              value={year}
              onChange={(next: number | null | undefined) => address.change('year', next?.toString() ?? null)}
              isIntegerOnly
              hasClear
            />
            <SiteFilter address={address} rights={['ViewStockCosts']} />
          </>
        )}
        none={t('annualBudgets.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<AnnualBudget & Record<string, unknown>>
          aria-label={t('annualBudgets.title')}
          data={[...data?.items ?? []]}
          idKey="id"
          columns={[
            {
              key: 'year', header: t('annualBudgets.year'), width: proportional(1, { minWidth: YEAR_WIDTH }),
              renderCell: (budget) => <Link href={annualPlanAddress(budget.id)}>{budget.year}</Link>,
            },
            {
              key: 'currency', header: t('parts.currency'), width: proportional(1, { minWidth: YEAR_WIDTH }),
              renderCell: ({ currency }) => <Text>{currency}</Text>,
            },
            {
              key: 'facilityIds', header: t('annualBudgets.sites'), width: proportional(2, { minWidth: CELL_WIDTH }),
              renderCell: ({ facilityIds }) => <Text>{facilityIds.map(nameOf).filter(Boolean).join(', ')}</Text>,
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (budget) => <States of={budget} />,
            },
            {
              key: 'planned', header: t('budgets.planned'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (budget) => <Planned of={budget} />,
            },
          ]}
        />
      </ListFrame>
    </VStack>
  );
}
