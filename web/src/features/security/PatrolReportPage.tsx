import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { useAmounts } from '../reports/useAmounts';
import { ReportFrame } from './ReportFrame';
import { usePatrolReport, useReportPeriod, type PatrolRow } from './reports';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 160;
const COUNT_WIDTH = 120;
const COUNTS = ['patrols', 'points', 'inTime', 'late', 'missed'] as const satisfies readonly (keyof PatrolRow)[];
const SITE_RIGHTS = ['ViewReports'] as const;

type Row = PatrolRow & { id: string };

/** How well each route was kept, in numbers only. */
export default function PatrolReportPage() {
  const { t } = useTranslation();
  const { count, percent } = useAmounts();
  const period = useReportPeriod();
  const { data, error } = usePatrolReport(period);
  return (
    <ReportFrame
      title={t('patrolReport.title')}
      help={t('patrolReport.help')}
      none={t('patrolReport.none')}
      period={period}
      rights={SITE_RIGHTS}
      data={data}
      error={error}
    >
      <FigureTable<Row & Record<string, unknown>>
        aria-label={t('patrolReport.title')}
        idKey="id"
        data={(data ?? []).map((row) => ({ ...row, id: row.programId }))}
        columns={[
          {
            key: 'routeName', header: t('patrolRoutes.one'), width: proportional(1, { minWidth: NAME_WIDTH }),
            renderCell: ({ routeName }) => <Text>{routeName}</Text>,
          },
          {
            key: 'facilityName', header: t('members.site'), width: proportional(1, { minWidth: NAME_WIDTH }),
            renderCell: ({ facilityName }) => <Text>{facilityName}</Text>,
          },
          {
            key: 'compliance', header: t('patrolReport.compliance'), width: proportional(1, { minWidth: COUNT_WIDTH }),
            // Points whose time still runs say nothing yet.
            renderCell: ({ inTime, late, missed }) => <Text>{inTime + late + missed > 0 ? percent(inTime, inTime + late + missed) : '–'}</Text>,
          },
          ...COUNTS.map((key) => ({
            key, header: t(`patrolReport.${key}`), width: proportional(1, { minWidth: COUNT_WIDTH }),
            renderCell: (row: Row) => <Text>{count(row[key])}</Text>,
          })),
        ]}
      />
    </ReportFrame>
  );
}
