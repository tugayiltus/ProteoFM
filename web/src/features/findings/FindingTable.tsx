import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { findingAddress, SEVERITY_COLORS, STATE_COLORS, type FindingItem } from './findings';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
/** Wide enough for the longest state in each language. */
const STATE_WIDTH = 190;

/** Findings below each other, with a link to the page of each. In the column of a form each finding is folded. */
export function FindingTable({ label, items, isFolded = false }: { label: string; items: FindingItem[]; isFolded?: boolean }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <RecordTable<FindingItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      isFolded={isFolded}
      columns={[
        {
          key: 'title', header: t('findings.finding'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ id, title }) => <Link href={findingAddress(id)}>{title}</Link>,
        },
        {
          key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: ({ state, isOverdue }) => (
            <HStack gap={1} wrap="wrap">
              <Badge variant={STATE_COLORS[state]} label={t(`findings.state.${state}`)} />
              {isOverdue && <Badge variant="error" label={t('findings.overdue')} />}
            </HStack>
          ),
        },
        {
          key: 'severity', header: t('findings.severity'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ severity }) => <Badge variant={SEVERITY_COLORS[severity]} label={t(`assets.${severity}`)} />,
        },
        {
          key: 'path', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ path, asset }) => (
            <VStack gap={0}>
              <Text>{placeName(path)}</Text>
              {asset && <Text type="supporting" color="secondary">{asset.name}</Text>}
            </VStack>
          ),
        },
        {
          key: 'responsibleName', header: t('workOrders.responsible'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ responsibleName }) => <Text>{responsibleName ?? '–'}</Text>,
        },
        {
          key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ dueAt, timeZone }) => <Text>{dueAt ? dateTimeIn(timeZone, dueAt) : '–'}</Text>,
        },
      ]}
    />
  );
}
