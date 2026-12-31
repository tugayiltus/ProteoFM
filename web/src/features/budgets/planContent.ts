import type { CostKind } from '../costs/costs';
import type { Numbers } from '../parts/useNumbers';
import type { useLines } from '../purchasing/useLines';
import { MONTHS, type AnnualAmount, type AnnualMonth } from './annual';

type Values = Record<string, string>;

/** One line of the form. Without a month the server spreads the amount over the year. */
export const lineValues = (line: string, { facilityId, kind, month, amount }: AnnualAmount): Values => ({
  [`${line}.facilityId`]: facilityId, [`${line}.kind`]: kind, [`${line}.month`]: month?.toString() ?? '', [`${line}.amount`]: amount.toString(),
});

const CENTS = 100;
const cents = (amount: number) => Math.round(amount * CENTS);

/** What the server makes of the amount of a year. A month without money has no line. */
const spreadOf = (year: number) => MONTHS
  .map((month) => ({ month, share: Math.round((year * month) / MONTHS.length) - Math.round((year * (month - 1)) / MONTHS.length) }))
  .filter(({ share }) => share !== 0);

/**
 * The lines for the form. The server keeps an amount for each month. Where these are nothing but the spread amount of a year, one line
 * without a month stands for them, as the person has typed it.
 */
export function foldedOf(lines: readonly AnnualMonth[]): AnnualAmount[] {
  const nameOf = ({ facilityId, kind }: AnnualMonth) => `${facilityId} ${kind}`;
  return [...new Set(lines.map(nameOf))].flatMap((name): AnnualAmount[] => {
    const group = lines.filter((line) => nameOf(line) === name);
    const year = group.reduce((sum, { amount }) => sum + cents(amount), 0);
    const spread = spreadOf(year);
    const isSpread = spread.length === group.length && spread.every(({ month, share }) => (
      group.some((line) => line.month === month && cents(line.amount) === share)
    ));
    return isSpread ? group.slice(0, 1).map(({ facilityId, kind }) => ({ facilityId, kind, month: null, amount: year / CENTS })) : group;
  });
}

const amountsOf = (lines: readonly string[]) => lines.map((line) => `${line}.amount`);

export const requiredOf = (lines: readonly string[]) => lines.flatMap((line) => [`${line}.facilityId`, `${line}.kind`, `${line}.amount`]);

export const contentOf = (values: Values, lines: readonly string[]): AnnualAmount[] => lines.map((line) => {
  const month = values[`${line}.month`];
  return {
    facilityId: values[`${line}.facilityId`] ?? '',
    kind: values[`${line}.kind`] as CostKind,
    month: month ? Number(month) : null,
    amount: Number(values[`${line}.amount`]),
  };
});

/** Sends a plan and says beside its lines and its year what the server refuses. */
export async function sendPlan(numbers: Numbers, { lines, send }: ReturnType<typeof useLines>, request: () => Promise<unknown>) {
  const amounts = amountsOf(lines);
  numbers.check([...amounts, 'year']);
  const withAmounts = () => numbers.explain(amounts, () => send(request), 'invalid');
  const withMonths = () => numbers.explain(lines.map((line) => `${line}.month`), withAmounts, 'budget_month_twice');
  await numbers.explain(['year'], withMonths, 'budget_year');
}
