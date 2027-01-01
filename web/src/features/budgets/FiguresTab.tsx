import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { FigureChart } from './FigureChart';
import { FigureValue } from './FigureValue';
import { useAnnualFigures, useMonthName, type AnnualFigures, type BudgetCell, type BudgetFigure } from './annual';
import { GROUPS, hiddenFrom, hiddenOf, SERIES, type Group, type Slice } from './figures';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 140;
const AMOUNT_WIDTH = 160;

/** The numbers of the plan by month, kind or site, in the words of the interface. */
function useSlices() {
  const { t } = useTranslation();
  const monthName = useMonthName();
  return (figures: AnnualFigures, group: Group): Slice[] => {
    const slice = (key: string, label: string, figure: BudgetFigure, isOwn: (cell: BudgetCell) => boolean): Slice => (
      { key, label, figure, hidden: hiddenOf(figure, figures.cells.filter(isOwn), figures) }
    );
    return {
      month: () => figures.months.map(({ month, figure }) => slice(month.toString(), monthName(month), figure, (cell) => cell.month === month)),
      kind: () => figures.kinds.map(({ kind, figure }) => slice(kind, t(`costs.kinds.${kind}`), figure, (cell) => cell.kind === kind)),
      site: () => figures.sites.map(({ facilityId, facilityName, figure }) => (
        slice(facilityId, facilityName, figure, (cell) => cell.facilityId === facilityId)
      )),
    }[group]();
  };
}

function FigureTable({ name, group, slices, currency }: { name: string; group: Group; slices: readonly Slice[]; currency: string }) {
  const { t } = useTranslation();
  return (
    <Table<Slice & Record<string, unknown>>
      aria-label={name}
      data={slices.map((slice) => ({ ...slice }))}
      idKey="key"
      columns={[
        {
          key: 'label', header: t(`annualBudgets.group.${group}`), width: proportional(1, { minWidth: NAME_WIDTH }),
          renderCell: ({ label }) => <Text>{label}</Text>,
        },
        ...SERIES.map((series) => ({
          key: series, header: t(`annualBudgets.series.${series}`), width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ figure, hidden }: Slice) => (
            <FigureValue value={figure[series]} currency={currency} hidden={hiddenFrom(series, hidden)} hasOver={series === 'available'} />
          ),
        })),
      ]}
    />
  );
}

/** Costs and orders that the plan does not know, because its amounts have another currency. */
function OtherCurrencies({ figures: { otherCurrencies } }: { figures: AnnualFigures }) {
  const { t } = useTranslation();
  const hidden = { labour: false, orders: false };
  return (
    <VStack gap={2}>
      <Heading level={2}>{t('annualBudgets.others')}</Heading>
      <Text color="secondary">{t('annualBudgets.othersHelp')}</Text>
      <Table<AnnualFigures['otherCurrencies'][number] & Record<string, unknown>>
        aria-label={t('annualBudgets.others')}
        data={[...otherCurrencies]}
        idKey="currency"
        columns={[
          {
            key: 'currency', header: t('parts.currency'), width: proportional(1, { minWidth: NAME_WIDTH }),
            renderCell: ({ currency }) => <Text>{currency}</Text>,
          },
          {
            key: 'actual', header: t('annualBudgets.series.actual'), width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ actual, currency }) => <FigureValue value={actual} currency={currency} hidden={{ ...hidden, labour: actual === null }} />,
          },
          {
            key: 'openCommitment', header: t('annualBudgets.series.openCommitment'), width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ openCommitment, currency }) => (
              <FigureValue value={openCommitment} currency={currency} hidden={{ ...hidden, orders: openCommitment === null }} />
            ),
          },
        ]}
      />
    </VStack>
  );
}

function Figures({ figures, group, onGroup }: { figures: AnnualFigures; group: Group; onGroup: (group: Group) => void }) {
  const { t } = useTranslation();
  const slices = useSlices()(figures, group);
  const { total, currency } = figures;
  const hidden = hiddenOf(total, figures.cells, figures);
  const name = t(`annualBudgets.by.${group}`);
  return (
    <>
      <Text color="secondary">
        {t('annualBudgets.ofVersion', { number: figures.versionNumber, state: t(`annualBudgets.state.${figures.state}`) })}
        {figures.state === 'Draft' && ` ${t('annualBudgets.draftFigures')}`}
      </Text>
      <VStack gap={2}>
        <Heading level={2}>{t('annualBudgets.total')}</Heading>
        <MetadataList label={HALF_FOR_LABELS}>
          {SERIES.map((series) => (
            <MetadataListItem key={series} label={t(`annualBudgets.series.${series}`)}>
              <FigureValue value={total[series]} currency={currency} hidden={hiddenFrom(series, hidden)} hasOver={series === 'available'} isStrong />
            </MetadataListItem>
          ))}
        </MetadataList>
        <Text type="supporting" color="secondary">{t('annualBudgets.figuresHelp')}</Text>
      </VStack>
      <VStack gap={4}>
        <Heading level={2}>{name}</Heading>
        <HStack wrap="wrap">
          <SegmentedControl label={t('annualBudgets.groupBy')} value={group} onChange={(next) => onGroup(next as Group)}>
            {GROUPS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`annualBudgets.group.${one}`)} />)}
          </SegmentedControl>
        </HStack>
        <FigureChart name={name} slices={slices} currency={currency} />
        <FigureTable name={name} group={group} slices={slices} currency={currency} />
      </VStack>
      {figures.otherCurrencies.length > 0 && <OtherCurrencies figures={figures} />}
    </>
  );
}

/** What the plan holds, what is spent, what is ordered, what is left and where it leads. */
export function FiguresTab({ id, address }: { id: string; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { data, error } = useAnnualFigures(id, address.id('site'));
  return (
    <VStack gap={6}>
      <SiteFilter address={address} rights={['ViewStockCosts']} />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Figures figures={data} group={oneOf(GROUPS, address.text('by')) ?? 'month'} onGroup={(next) => address.change('by', next)} />}
    </VStack>
  );
}
