import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { SEVERITY_COLORS } from '../findings/findings';
import { INCIDENT_COLORS, incidentAddress, type IncidentItem } from './incidents';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 150;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 160;

/** Incidents one below the other, in the list and in a handover. */
export function IncidentTable({ label, incidents }: { label: string; incidents: readonly IncidentItem[] }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <RecordTable<IncidentItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={[...incidents]}
      columns={[
        {
          key: 'title', header: t('incidents.one'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ id, title, path }) => (
            <VStack gap={0}>
              <Link href={incidentAddress(id)}>{title}</Link>
              <Text type="supporting" color="secondary">{placeName(path)}</Text>
            </VStack>
          ),
        },
        {
          key: 'severity', header: t('findings.severity'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ severity }) => <HStack><Badge variant={SEVERITY_COLORS[severity]} label={t(`assets.${severity}`)} /></HStack>,
        },
        {
          key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: ({ state, firstResponseAt }) => (
            <VStack gap={0}>
              <HStack><Badge variant={INCIDENT_COLORS[state]} label={t(`incidents.states.${state}`)} /></HStack>
              {!firstResponseAt && state === 'Open' && <Text type="supporting">{t('incidents.unanswered')}</Text>}
            </VStack>
          ),
        },
        {
          key: 'occurredAt', header: t('incidents.occurredAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ occurredAt, timeZone }) => <Text>{dateTimeIn(timeZone, occurredAt)}</Text>,
        },
        {
          key: 'holderName', header: t('incidents.holder'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ holderName }) => <Text>{holderName ?? '–'}</Text>,
        },
      ]}
    />
  );
}
