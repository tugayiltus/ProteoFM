import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import type { WorkOrderDetails, WorkOrderStatus } from '../workOrders/workOrders';
import { ResultBadge } from './ResultBadge';
import { inspectionAddress, STATUS_COLORS, useCreateInspection, useWorkInspections, type InspectionItem } from './inspections';

/** The technician has finished the work, so the form should be there. */
const DELIVERED: readonly WorkOrderStatus[] = ['PendingReview', 'Closed'];

function Line({ item }: { item: InspectionItem }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { status, handedInAt, startedAt, timeZone } = item;
  const time = handedInAt ?? startedAt;
  return (
    <VStack gap={1}>
      <Link href={inspectionAddress(item.id)}>{item.procedure.title}</Link>
      <HStack gap={2} wrap="wrap">
        <Badge variant={STATUS_COLORS[status]} label={t(`inspections.states.${status}`)} />
        {status === 'HandedIn' && <ResultBadge isNonconforming={item.isNonconforming} score={item.score} />}
      </HStack>
      {time && <Text type="supporting" color="secondary">{dateTimeIn(timeZone, time)}</Text>}
    </VStack>
  );
}

/** The filled-in forms of one piece of work, and the way to fill in one. Work without a procedure has none. */
export function WorkInspection({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const navigate = useNavigate();
  const create = useCreateInspection();
  const { data, error } = useWorkInspections(workOrder);
  const start = useMutation({
    mutationFn: () => create({ workOrderId: workOrder.id }),
    onSuccess: (id) => (id ? navigate(inspectionAddress(id)) : undefined),
  });
  if (!workOrder.procedure) {
    return null;
  }

  const items = data?.items ?? [];
  const isOpen = items.some(({ status }) => status === 'Open');
  const isHandedIn = items.some(({ status }) => status === 'HandedIn');
  const canStart = data !== undefined && !isOpen && workOrder.canWork && workOrder.status === 'InProgress';
  const isMissing = data !== undefined && !isHandedIn && DELIVERED.includes(workOrder.status)
    && isAllowedIn(account, 'ManageWorkOrders', workOrder.facilityId);
  return (
    <SettingsGroup title={t('inspections.ofWork')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {isMissing && <Banner status="warning" container="card" title={t('inspections.missing')} />}
      {data && items.length === 0 && !isMissing && <Text color="secondary">{t('inspections.notStarted')}</Text>}
      {items.map((item) => <Line key={item.id} item={item} />)}
      {canStart && (
        <VStack gap={2}>
          <ProblemBanner error={start.error} />
          <Unconfirmed error={start.error} />
          {isHandedIn && <Text color="secondary">{t('inspections.startAgainHelp')}</Text>}
          <HStack>
            <Button
              label={t(isHandedIn ? 'inspections.startAgain' : 'inspections.start')}
              variant={isHandedIn ? 'secondary' : 'primary'}
              isLoading={start.isPending}
              onClick={() => start.mutate()}
            />
          </HStack>
        </VStack>
      )}
    </SettingsGroup>
  );
}
