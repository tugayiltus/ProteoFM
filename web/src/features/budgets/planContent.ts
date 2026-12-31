import type { CostKind } from '../costs/costs';
import type { Numbers } from '../parts/useNumbers';
import type { useLines } from '../purchasing/useLines';
import type { AnnualAmount } from './annual';

type Values = Record<string, string>;

export const NEW_LINE = 'line0';

/** One line of the form. Without a month the server spreads the amount over the year. */
export const lineValues = (line: string, { facilityId, kind, month, amount }: AnnualAmount): Values => ({
  [`${line}.facilityId`]: facilityId, [`${line}.kind`]: kind, [`${line}.month`]: month?.toString() ?? '', [`${line}.amount`]: amount.toString(),
});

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
