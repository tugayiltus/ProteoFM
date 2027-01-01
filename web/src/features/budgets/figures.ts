import type { AnnualFigures, BudgetCell, BudgetFigure } from './annual';

/** The numbers of a plan in their fixed order. The colors of the drawing follow it too. */
export const SERIES = ['planned', 'actual', 'openCommitment', 'available', 'forecast'] as const satisfies readonly (keyof BudgetFigure)[];
/** What the drawing compares: the plan in one bar, what is spent and ordered together in the other. */
export const PARTS = ['actual', 'openCommitment'] as const satisfies readonly Series[];
export const DRAWN = ['planned', ...PARTS] as const satisfies readonly Series[];
export type Series = typeof SERIES[number];

export const GROUPS = ['month', 'kind', 'site'] as const;
export type Group = typeof GROUPS[number];

/** What the person may not see of a figure. Then a sum is not whole, and what follows from it is not shown. */
export interface Hidden { labour: boolean; orders: boolean }

export function hiddenOf(figure: BudgetFigure, cells: readonly BudgetCell[], { isWithoutLabour, isWithoutOrders }: AnnualFigures): Hidden {
  const labour = figure.actual === null || cells.some((cell) => cell.figure.actual === null);
  const orders = figure.openCommitment === null || cells.some((cell) => cell.figure.openCommitment === null);
  const isUnexplained = !labour && !orders && (figure.available === null || figure.forecast === null);
  return isUnexplained ? { labour: isWithoutLabour, orders: isWithoutOrders } : { labour, orders };
}

/** Only what a number is made of can hide something from it. */
export const hiddenFrom = (series: Series, { labour, orders }: Hidden): Hidden => ({
  labour: labour && series !== 'planned' && series !== 'openCommitment',
  orders: orders && series !== 'planned' && series !== 'actual',
});

export interface Slice { key: string; label: string; figure: BudgetFigure; hidden: Hidden }
