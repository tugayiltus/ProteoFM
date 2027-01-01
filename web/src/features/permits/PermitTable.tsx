import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { workOrderAddress } from '../workOrders/workOrders';
import { permitAddress, permitTypeName, PERMIT_COLORS, type PermitItem } from './permits';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 150;
const STATE_WIDTH = 185;

/** Permits one below the other. On the page of the work its title is known. */
export function PermitTable({ label, permits, isOfOneWork = false }: { label: string; permits: readonly PermitItem[]; isOfOneWork?: boolean }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <RecordTable<PermitItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={[...permits]}
      columns={[
        {
          key: 'type', header: t('permits.one'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ id, type, applicantName }) => (
            <VStack gap={0}>
              <Link href={permitAddress(id)}>{permitTypeName(t, type)}</Link>
              <Text type="supporting" color="secondary">{applicantName ?? t('workPage.formerMember')}</Text>
            </VStack>
          ),
        },
        ...(isOfOneWork ? [] : [{
          key: 'workOrderTitle', header: t('permits.work'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: ({ workOrderId, workOrderNumber, workOrderTitle, place }: PermitItem) => (
            <VStack gap={0}>
              <Link href={workOrderAddress(workOrderId)}>{`${workOrderNumber} ${workOrderTitle}`}</Link>
              <Text type="supporting" color="secondary">{placeName(place)}</Text>
            </VStack>
          ),
        }]),
        {
          key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: ({ state }) => <HStack><Badge variant={PERMIT_COLORS[state]} label={t(`permits.states.${state}`)} /></HStack>,
        },
        {
          key: 'validFrom', header: t('permits.period'), width: proportional(1, { minWidth: TITLE_WIDTH }),
          renderCell: ({ validFrom, validUntil, timeZone }) => (
            <VStack gap={0}>
              <Text>{`${dateTimeIn(timeZone, validFrom)} – ${dateTimeIn(timeZone, validUntil)}`}</Text>
              <Text type="supporting" color="secondary">{timeZone}</Text>
            </VStack>
          ),
        },
      ]}
    />
  );
}
