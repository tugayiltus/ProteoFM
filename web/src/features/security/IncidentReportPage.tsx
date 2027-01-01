import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { SEVERITY_COLORS } from '../findings/findings';
import { useAmounts } from '../reports/useAmounts';
import { ReportFrame } from './ReportFrame';
import { useIncidentReport, useReportPeriod, type IncidentRow } from './reports';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 160;
const COUNT_WIDTH = 130;
const COUNTS = ['incidents', 'answered', 'open'] as const satisfies readonly (keyof IncidentRow)[];
const TIMES = ['averageMinutes', 'longestMinutes'] as const satisfies readonly (keyof IncidentRow)[];
const SITE_RIGHTS = ['HandleIncidents'] as const;

type Row = IncidentRow & { id: string };

/** How fast incidents were answered, in numbers only and only for people who may see incidents. */
export default function IncidentReportPage() {
  const { t } = useTranslation();
  const { count, lasting } = useAmounts();
  const period = useReportPeriod();
  const { data, error } = useIncidentReport(period);
  return (
    <ReportFrame
      title={t('incidentReport.title')}
      help={t('incidentReport.help')}
      none={t('incidentReport.none')}
      period={period}
      rights={SITE_RIGHTS}
      data={data}
      error={error}
    >
      <FigureTable<Row & Record<string, unknown>>
        aria-label={t('incidentReport.title')}
        idKey="id"
        data={(data ?? []).map((row) => ({ ...row, id: `${row.facilityId}/${row.severity}` }))}
        columns={[
          {
            key: 'facilityName', header: t('members.site'), width: proportional(1, { minWidth: NAME_WIDTH }),
            renderCell: ({ facilityName }) => <Text>{facilityName}</Text>,
          },
          {
            key: 'severity', header: t('findings.severity'), width: proportional(1, { minWidth: COUNT_WIDTH }),
            renderCell: ({ severity }) => <HStack><Badge variant={SEVERITY_COLORS[severity]} label={t(`assets.${severity}`)} /></HStack>,
          },
          ...COUNTS.map((key) => ({
            key, header: t(`incidentReport.${key}`), width: proportional(1, { minWidth: COUNT_WIDTH }),
            renderCell: (row: Row) => <Text>{count(row[key])}</Text>,
          })),
          ...TIMES.map((key) => ({
            key, header: t(`incidentReport.${key}`), width: proportional(1, { minWidth: COUNT_WIDTH }),
            renderCell: (row: Row) => <Text>{row[key] === null ? '–' : lasting(row[key])}</Text>,
          })),
        ]}
      />
    </ReportFrame>
  );
}
