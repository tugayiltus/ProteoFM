import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS, workOrderAddress } from '../workOrders/workOrders';
import type { FindingWork } from './findings';

/** Work of a finding or of a held batch. Whoever may not open it reads only its number, its state and its team. */
export function RelatedWork({ work: { number, status, teamName, details } }: { work: FindingWork }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  return (
    <VStack gap={1}>
      {details ? <Link href={workOrderAddress(details.workOrderId)}>{`${number} ${details.title}`}</Link> : <Text>{number}</Text>}
      <HStack><Badge variant={STATUS_COLORS[status]} label={statusName(status)} /></HStack>
      {!details && teamName && <Text>{`${t('approvals.team')}: ${teamName}`}</Text>}
    </VStack>
  );
}
