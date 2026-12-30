import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { ReportItem } from './catalogue';
import { MEASURES, type ReportDimension, type ReportFigure, type ReportMeasure, type ReportSlice, type ReportUnit } from './result';

const HUNDRED = 100;
const TIME_UNITS = { Minutes: 'minute', Hours: 'hour', Days: 'day' } as const;
const isTime = (unit: ReportUnit): unit is keyof typeof TIME_UNITS => unit in TIME_UNITS;
const DAY_LENGTH = 'YYYY-MM-DD'.length;

/** Writes the figures of a report in its unit. Without a value the text says so, because no data is not the same as zero. */
export function useFigures() {
  const { t, i18n } = useTranslation();
  const { day } = useDates();
  const write = (value: number, options: Intl.NumberFormatOptions = {}) => (
    new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 2, ...options }).format(value)
  );
  const amount = (value: number | null, unit: ReportUnit, own: string | null = null): string => {
    if (value === null) {
      return t('reportResult.noData');
    }

    if (unit === 'Percent') {
      return write(value / HUNDRED, { style: 'percent', maximumFractionDigits: 1 });
    }

    if (isTime(unit)) {
      return write(value, { style: 'unit', unit: TIME_UNITS[unit], unitDisplay: 'long', maximumFractionDigits: 1 });
    }

    if (unit === 'Money' && own) {
      return write(value, { style: 'currency', currency: own });
    }

    return own ? `${write(value)} ${own}` : write(value);
  };
  const figure = ({ value, unit: own }: Pick<ReportFigure, 'value' | 'unit'>, unit: ReportUnit) => amount(value, unit, own);
  /** One of the numbers of a figure. Only its value has the unit of the report. */
  const measured = (one: ReportFigure, measure: ReportMeasure, unit: ReportUnit) => (
    measure === 'Value' ? figure(one, unit) : write(MEASURES[measure](one) ?? 0)
  );
  /** Different units cannot be added, so each stands for itself. */
  const figures = (all: readonly ReportFigure[], unit: ReportUnit, measure: ReportMeasure = 'Value') => (
    all.length === 0 ? t('reportResult.noData') : all.map((one) => measured(one, measure, unit)).join(', ')
  );
  /** How a value came about. A share and an average are made of two other numbers, so both are shown. */
  const basis = ({ numerator, denominator, rows }: ReportFigure, { fold }: Pick<ReportItem, 'fold'>) => (
    fold === 'Share' || fold === 'Mean'
      ? t('reportResult.basis', { numerator: write(numerator), denominator: write(denominator) })
      : t('reportResult.rowCount', { count: rows })
  );
  const sliceName = ({ name, on }: Pick<ReportSlice, 'name' | 'on'>, dimension: ReportDimension) => {
    if (on === null) {
      return name || t('reportResult.nothing');
    }

    return dimension === 'Month'
      ? new Intl.DateTimeFormat(i18n.language, { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(on.slice(0, DAY_LENGTH)))
      : day(on);
  };
  return { number: write, amount, figure, measured, figures, basis, sliceName };
}
