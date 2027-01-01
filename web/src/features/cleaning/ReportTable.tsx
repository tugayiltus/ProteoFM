import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { useAmounts } from '../reports/useAmounts';
import type { ReportRow } from './report';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 160;
const COUNT_WIDTH = 120;
const COUNTS = ['rounds', 'completeRounds', 'planned', 'done', 'madeUp', 'cleanedAgain'] as const satisfies readonly (keyof ReportRow)[];

type Row = ReportRow & { id: string };

/** One line for each zone and shift, in numbers only. */
export function ReportTable({ rows }: { rows: readonly ReportRow[] }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const name = (key: 'facilityName' | 'zoneName' | 'shift', header: string) => ({
    key, header, width: proportional(1, { minWidth: NAME_WIDTH }), renderCell: (row: Row) => <Text>{row[key]}</Text>,
  });
  return (
    <FigureTable<Row & Record<string, unknown>>
      aria-label={t('cleaningReport.title')}
      idKey="id"
      data={rows.map((row) => ({ ...row, id: `${row.zoneId}/${row.shift}` }))}
      columns={[
        name('zoneName', t('cleaningPrograms.zone')),
        name('shift', t('cleaningPrograms.shift')),
        name('facilityName', t('members.site')),
        ...COUNTS.map((key) => ({
          key, header: t(`cleaningReport.${key}`), width: proportional(1, { minWidth: COUNT_WIDTH }),
          renderCell: (row: Row) => <Text>{count(row[key])}</Text>,
        })),
      ]}
    />
  );
}
