import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { RecurrenceDialog } from './RecurrenceDialog';
import { useSendWork } from './fulfilment';
import { canRecur, timeOf, useRecurrence, type RecurrenceState } from './repetition';
import { workOrderAddress, type WorkOrderDetails } from './workOrders';

/** The rule in words, and what it does next. */
function Rule({ id, timeZone, state }: { id: string; timeZone: string; state: RecurrenceState }) {
  const { t } = useTranslation();
  const { day, dateTimeIn } = useDates();
  const { rule, nextAt, outcome, sourceId, latestId } = state;
  if (!rule) {
    return <Text color="secondary">{t('workPage.noRule')}</Text>;
  }

  return (
    <MetadataList label={HALF_FOR_LABELS}>
      <MetadataListItem label={t('workPage.mode')}>{t(`workPage.by${rule.mode}`)}</MetadataListItem>
      <MetadataListItem label={t('workPage.interval')}>{t(`workPage.distance${rule.unit}`, { count: rule.every })}</MetadataListItem>
      {rule.localMinute !== null && <MetadataListItem label={t('workPage.time')}>{timeOf(rule.localMinute)}</MetadataListItem>}
      {outcome
        ? <MetadataListItem label={t('requests.status')}>{t(outcome === 'Finished' ? 'workPage.finished' : 'workPage.stopped')}</MetadataListItem>
        : <MetadataListItem label={t('workPage.next')}>{nextAt ? dateTimeIn(timeZone, nextAt) : t('workPage.waitsForClosing')}</MetadataListItem>}
      {rule.endsOn && <MetadataListItem label={t('workPage.endsOn')}>{day(rule.endsOn)}</MetadataListItem>}
      {sourceId !== id && (
        <MetadataListItem label={t('workPage.source')}><Link href={workOrderAddress(sourceId)}>{t('workPage.openSource')}</Link></MetadataListItem>
      )}
      {latestId !== id && latestId !== sourceId && (
        <MetadataListItem label={t('workPage.latest')}><Link href={workOrderAddress(latestId)}>{t('workPage.openLatest')}</Link></MetadataListItem>
      )}
    </MetadataList>
  );
}

/** How the work is made again. Everybody who sees the work reads it, and whoever plans at the site changes it. */
export function Recurrence({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = useOrgId();
  const send = useSendWork();
  const [isOpen, setIsOpen] = useState(false);
  const { id, status, facilityId, timeZone } = workOrder;
  const { data, error } = useRecurrence(id);
  const isActive = data !== undefined && data.rule !== null && data.outcome === null;
  // The button that stopped the rule goes away with it, and the one beside it stays.
  const change = useRef<HTMLButtonElement>(null);
  useFocusAfter(isActive, change);
  useFocusAfter(isOpen);
  const isPlanner = isAllowedIn(account, 'ManageWorkOrders', facilityId);
  const stop = (version: number) => send([orgId, id, 'recurrence', 'stop', version], (headers) => (
    unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/recurrence/stop', { params: { path: { orgId, id } }, body: { version }, headers }))
  ));
  return (
    <SettingsGroup title={t('workPage.recurrence')} help={t('workOrders.dueHelp', { zone: timeZone })}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Rule id={id} timeZone={timeZone} state={data} />}
      {data && isPlanner && (
        <HStack gap={2} wrap="wrap">
          {canRecur(status) && (
            <Button ref={change} label={t(isActive ? 'workPage.changeRecurrence' : 'workPage.setRecurrence')} onClick={() => setIsOpen(true)} />
          )}
          {isActive && (
            <ConfirmButton
              label={t('workPage.stopRecurrence')}
              question={t('workPage.stopQuestion')}
              onConfirm={() => stop(data.version)}
              isRepeatable
            />
          )}
        </HStack>
      )}
      {data && isOpen && <RecurrenceDialog workOrder={workOrder} state={data} onClose={() => setIsOpen(false)} />}
    </SettingsGroup>
  );
}
