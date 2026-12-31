import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { CostLinks } from '../costs/CostLinks';
import { useLocationTree } from '../locations/locations';
import { addDays, addMonths } from '../maintenance/days';
import { Interval } from '../maintenance/labels';
import { planAddress } from '../maintenance/maintenance';
import { useMoney } from '../purchasing/useMoney';
import { SiteFilter } from '../reports/SiteFilter';
import { possibleDay, withDay } from '../reports/period';
import { todayIn } from '../vendors/vendors';
import { RECURRENCE_UNITS } from '../workOrders/repetition';
import { PlanPicker } from './PlanPicker';
import { LONGEST_DISTANCE, SHORTEST_DISTANCE, useScenario, type Scenario, type ScenarioAmount, type ScenarioComparison, type ScenarioPlan } from './scenario';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const CELL_WIDTH = 130;
/** The usual period: the twelve months after this one. */
const USUAL_MONTHS = 12;

const isDistance = (every: number) => Number.isInteger(every) && every >= SHORTEST_DISTANCE && every <= LONGEST_DISTANCE;

/** Money of several currencies, one below the other. Without closed work nobody knows what a work costs. */
function Amounts({ amounts, none }: { amounts: readonly ScenarioAmount[]; none: string }) {
  const { money } = useMoney();
  return amounts.length === 0 ? <Text color="secondary">{none}</Text> : (
    <VStack gap={0.5}>{amounts.map(({ currency, amount }) => <Text key={currency}>{money(amount, currency)}</Text>)}</VStack>
  );
}

/** Both distances over the same days. The difference is said in words, so that nobody has to guess what a sign means. */
function Comparison({ comparison: { current, alternative, worksDifference, costDifference } }: { comparison: ScenarioComparison }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const unknown = t('budgetScenario.costUnknown');
  const costText = ({ currency, amount }: ScenarioAmount) => {
    const text = money(Math.abs(amount), currency);
    if (amount === 0) {
      return t('budgetScenario.sameCost', { currency });
    }
    return t(amount > 0 ? 'budgetScenario.costMore' : 'budgetScenario.costLess', { amount: text });
  };
  const worksText = () => {
    if (worksDifference === 0) {
      return t('budgetScenario.sameWorks');
    }
    return t(worksDifference > 0 ? 'budgetScenario.worksMore' : 'budgetScenario.worksFewer', { count: Math.abs(worksDifference) });
  };
  const rows = [{ key: 'current' as const, ...current }, { key: 'alternative' as const, ...alternative }];
  return (
    <VStack gap={2}>
      <Heading level={2}>{t('budgetScenario.comparison')}</Heading>
      <Table<typeof rows[number] & Record<string, unknown>>
        aria-label={t('budgetScenario.comparison')}
        data={rows}
        idKey="key"
        columns={[
          {
            key: 'key', header: t('budgetScenario.distance'), width: proportional(1, { minWidth: NAME_WIDTH }),
            renderCell: ({ key, unit, every }) => (
              <VStack gap={0.5}>
                <Interval unit={unit} every={every} />
                <Text type="supporting" color="secondary">{t(`budgetScenario.${key}`)}</Text>
              </VStack>
            ),
          },
          {
            key: 'works', header: t('budgetScenario.works'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ works }) => <Text>{works}</Text>,
          },
          {
            key: 'costs', header: t('budgetScenario.cost'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ costs }) => <Amounts amounts={costs} none={unknown} />,
          },
        ]}
      />
      <Text weight="semibold">{t('budgetScenario.difference')}</Text>
      <Text>{worksText()}</Text>
      {costDifference.length === 0
        ? <Text>{unknown}</Text>
        : costDifference.map((one) => <Text key={one.currency}>{costText(one)}</Text>)}
    </VStack>
  );
}

function PlannedWorks({ scenario: { plans, totals } }: { scenario: Scenario }) {
  const { t } = useTranslation();
  const { data: tree } = useLocationTree();
  return (
    <VStack gap={2}>
      <Heading level={2}>{t('budgetScenario.plans')}</Heading>
      {plans.length === 0 ? <Text>{t('budgetScenario.noWorks')}</Text> : (
        <>
          <Table<ScenarioPlan & Record<string, unknown>>
            aria-label={t('budgetScenario.plans')}
            data={plans.map((plan) => ({ ...plan }))}
            idKey="planId"
            columns={[
              {
                key: 'title', header: t('maintenance.plan'), width: proportional(2, { minWidth: NAME_WIDTH }),
                renderCell: ({ planId, title, facilityId }) => (
                  <VStack gap={0.5}>
                    <Link href={planAddress(planId)}>{title}</Link>
                    <Text type="supporting" color="secondary">{tree?.find(({ id }) => id === facilityId)?.name}</Text>
                  </VStack>
                ),
              },
              {
                key: 'every', header: t('budgetScenario.distance'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ unit, every }) => <Interval unit={unit} every={every} />,
              },
              {
                key: 'works', header: t('budgetScenario.works'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ works }) => <Text>{works}</Text>,
              },
              {
                key: 'costs', header: t('budgetScenario.cost'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ costs }) => <Amounts amounts={costs} none={t('budgetScenario.costUnknown')} />,
              },
            ]}
          />
          <Text weight="semibold">{t('budgetScenario.total')}</Text>
          <Amounts amounts={totals} none={t('budgetScenario.costUnknown')} />
          <Text type="supporting" color="secondary">{t('budgetScenario.costHelp')}</Text>
        </>
      )}
    </VStack>
  );
}

function EarlierUse({ scenario: { earlierUse } }: { scenario: Scenario }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const { data: tree } = useLocationTree();
  return (
    <VStack gap={2}>
      <Heading level={2}>{t('budgetScenario.earlier')}</Heading>
      <Text color="secondary">{t('budgetScenario.earlierHelp')}</Text>
      {earlierUse.length === 0 ? <Text>{t('budgetScenario.noEarlier')}</Text> : (
        <Table<Scenario['earlierUse'][number] & Record<string, unknown>>
          aria-label={t('budgetScenario.earlier')}
          data={earlierUse.map((use) => ({ ...use, key: `${use.facilityId} ${use.kind} ${use.currency}` }))}
          idKey="key"
          columns={[
            {
              key: 'facilityId', header: t('members.site'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ facilityId }) => <Text>{tree?.find(({ id }) => id === facilityId)?.name}</Text>,
            },
            {
              key: 'kind', header: t('costs.kind'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`costs.kinds.${kind}`)}</Text>,
            },
            {
              key: 'amount', header: t('costs.amount'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ amount, currency }) => <Text>{money(amount, currency)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}

/** Tries the maintenance of a period on paper. The whole question stands in the address, so it can be sent to somebody. */
export default function ScenarioPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data: tree } = useLocationTree();
  const facilityId = address.id('site');
  const planId = address.id('plan');
  const today = todayIn(tree?.find(({ id }) => id === facilityId)?.timeZone ?? account.organization.timeZone);
  const from = possibleDay(address.text('from')) ?? addMonths(today, 1);
  const chosenEnd = possibleDay(address.text('to'));
  const to = chosenEnd && chosenEnd >= from ? chosenEnd : addDays(addMonths(from, USUAL_MONTHS), -1);
  const every = address.text('every') ? Number(address.text('every')) : null;
  const unit = oneOf(RECURRENCE_UNITS, address.text('unit')) ?? 'Month';
  const isWrong = every !== null && !isDistance(every);
  // Half a question compares nothing. The plans of the period are shown all the same.
  const asked = planId !== null && every !== null && !isWrong ? { planId, every, unit } : { planId: null, every: null, unit: null };
  const { data, error, isFetching } = useScenario({ from, to, facilityId, ...asked });
  const isTooLong = error instanceof ApiError && 'to' in error.fields;
  const dayField = (name: 'from' | 'to', value: string) => ({
    value,
    onChange: (next: string) => {
      const { from: first, to: last } = withDay({ today: false, from, to }, name, next || null);
      address.changeAll({ from: first, to: last });
    },
    isRequired: false,
    status: name === 'to' && isTooLong ? { type: 'error' as const, message: t('fieldError.maintenance_range') } : undefined,
  });
  return (
    <Page title={t('budgetScenario.title')} actions={<CostLinks />}>
      <Banner status="info" title={t('budgetScenario.changesNothing')} description={t('budgetScenario.help')} />
      <SettingsGroup title={t('budgetScenario.period')} help={t('budgetScenario.periodHelp')}>
        <SiteFilter address={address} rights={['ManageWorkOrders']} />
        <DayInput label={t('period.from')} input={dayField('from', from)} />
        <DayInput label={t('period.to')} input={dayField('to', to)} />
      </SettingsGroup>
      <SettingsGroup title={t('budgetScenario.otherDistance')} help={t('budgetScenario.otherDistanceHelp')}>
        <PlanPicker
          key={facilityId}
          value={planId}
          title={data?.plans.find((plan) => plan.planId === planId)?.title}
          site={facilityId}
          onChange={(id) => address.choose('plan', id)}
        />
        <NumberInput
          label={t('workPage.every')}
          value={every}
          onChange={(next: number | null | undefined) => address.change('every', next?.toString() ?? null)}
          isIntegerOnly
          hasClear
          {...(isWrong && { status: { type: 'error' as const, message: t('fieldError.recurrence_every_range') } })}
        />
        <Selector
          label={t('workPage.unit')}
          value={unit}
          onChange={(next) => address.change('unit', next)}
          options={RECURRENCE_UNITS.map((value) => ({ value, label: t(`workPage.unit${value}`) }))}
        />
      </SettingsGroup>
      <ProblemBanner error={error} texts={planId ? { not_found: t('budgetScenario.planNotFound') } : undefined} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && !error && (
        <VStack gap={6} aria-busy={isFetching}>
          {data.isWithoutLabour && <Text>{t('budgetScenario.withoutLabour')}</Text>}
          {asked.planId && data.comparison?.planId === asked.planId && <Comparison comparison={data.comparison} />}
          <PlannedWorks scenario={data} />
          <EarlierUse scenario={data} />
        </VStack>
      )}
    </Page>
  );
}
