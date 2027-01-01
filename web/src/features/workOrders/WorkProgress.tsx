import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { TranslatedText } from '../translations/TranslatedText';
import { Escalations } from './Escalations';
import { Times } from './Times';
import { WorkFiles } from './WorkFiles';
import type { WorkOrderDetails } from './workOrders';

/** The times that the service target sets, and what became of them. */
function Target({ workOrder: { sla, timeZone } }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  if (!sla) {
    return null;
  }

  const time = (instant: string, isLate = false) => `${dateTimeIn(timeZone, instant)}${isLate ? ` · ${t('fieldWork.late')}` : ''}`;
  return (
    <SettingsGroup title={t('fieldWork.target')} help={t('workOrders.dueHelp', { zone: timeZone })}>
      <MetadataList label={HALF_FOR_LABELS}>
        {sla.responseDueAt && <MetadataListItem label={t('fieldWork.responseDue')}>{time(sla.responseDueAt, sla.isResponseLate)}</MetadataListItem>}
        {sla.respondedAt && <MetadataListItem label={t('fieldWork.responded')}>{time(sla.respondedAt)}</MetadataListItem>}
        {sla.resolutionDueAt && <MetadataListItem label={t('fieldWork.resolutionDue')}>{time(sla.resolutionDueAt, sla.isResolutionLate)}</MetadataListItem>}
        {sla.pausedAt && <MetadataListItem label={t('fieldWork.paused')}>{time(sla.pausedAt)}</MetadataListItem>}
        {sla.endedAt && <MetadataListItem label={t('workPage.clockEnded')}>{time(sla.endedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Outcome({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { holdReason, holdNote, postponedUntil, reviewNote, solution, closureCode, submittedAt, closedAt, timeZone } = workOrder;
  if (!holdReason && !postponedUntil && !reviewNote && !solution && !submittedAt && !closedAt) {
    return null;
  }

  return (
    <SettingsGroup title={t('fieldWork.progress')}>
      <MetadataList label={HALF_FOR_LABELS}>
        {holdReason && <MetadataListItem label={t('fieldWork.heldFor')}>{t(`holdReason.${holdReason}`)}</MetadataListItem>}
        {holdNote && (
          <MetadataListItem label={t('fieldWork.note')}><Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{holdNote}</Text></MetadataListItem>
        )}
        {postponedUntil && <MetadataListItem label={t('fieldWork.postponedUntil')}>{dateTimeIn(timeZone, postponedUntil)}</MetadataListItem>}
        {reviewNote && (
          <MetadataListItem label={t('fieldWork.reviewNote')}><Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{reviewNote}</Text></MetadataListItem>
        )}
        {solution && (
          <MetadataListItem label={t('fieldWork.solution')}>
            <TranslatedText kind="Report" shown="solution" source={{ id: workOrder.id, texts: { solution } }} />
          </MetadataListItem>
        )}
        {closureCode && <MetadataListItem label={t('closureCodes.code')}>{closureCode.name}</MetadataListItem>}
        {submittedAt && <MetadataListItem label={t('fieldWork.submittedAt')}>{dateTimeIn(timeZone, submittedAt)}</MetadataListItem>}
        {closedAt && <MetadataListItem label={t('fieldWork.closedAt')}>{dateTimeIn(timeZone, closedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Evidence({ workOrder: { evidence: { requiresPhoto, requiresClosureCode, leastMinutes } } }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  if (!requiresPhoto && !requiresClosureCode && leastMinutes === null) {
    return null;
  }

  return (
    <SettingsGroup title={t('requestCategories.evidence')}>
      <MetadataList label={HALF_FOR_LABELS}>
        {requiresPhoto && <MetadataListItem label={t('requestCategories.requiresPhoto')}>{t('common.yes')}</MetadataListItem>}
        {requiresClosureCode && <MetadataListItem label={t('requestCategories.requiresClosureCode')}>{t('common.yes')}</MetadataListItem>}
        {leastMinutes !== null && (
          <MetadataListItem label={t('requestCategories.leastMinutes')}>{t('requestCategories.atLeast', { minutes: leastMinutes })}</MetadataListItem>
        )}
      </MetadataList>
    </SettingsGroup>
  );
}

/** How the work goes and what it has left behind. */
export function WorkProgress({ workOrder }: { workOrder: WorkOrderDetails }) {
  return (
    <>
      <Outcome workOrder={workOrder} />
      <Target workOrder={workOrder} />
      <Escalations workOrder={workOrder} />
      <Evidence workOrder={workOrder} />
      <Times workOrder={workOrder} />
      <WorkFiles workOrder={workOrder} />
    </>
  );
}
