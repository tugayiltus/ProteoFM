import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { findingAddress, STATE_COLORS } from '../findings/findings';
import { inspectionAddress } from '../inspections/inspections';
import { workOrderAddress, type WorkOrderDetails } from '../workOrders/workOrders';
import { AssignControlDialog } from './AssignControlDialog';
import { useLastControlsOf, type LastControlItem } from './controls';
import { LastControlBadge, Notice } from './labels';

/** What the control found, what was done about it, and what keeps it from happening again. */
function Finding({ finding: { id, title, state, correctiveWork, corrections } }: { finding: LastControlItem['findings'][number] }) {
  const { t } = useTranslation();
  return (
    <VStack gap={1}>
      <HStack gap={2} wrap="wrap">
        <Text>{`${t('findings.finding')}:`}</Text>
        <Link href={findingAddress(id)}>{title}</Link>
        <Badge variant={STATE_COLORS[state]} label={t(`findings.state.${state}`)} />
      </HStack>
      {correctiveWork && (
        <HStack gap={2} wrap="wrap">
          <Text>{`${t('findings.correctiveWork')}:`}</Text>
          <Link href={workOrderAddress(correctiveWork.id)}>{`${correctiveWork.number} ${correctiveWork.title}`}</Link>
        </HStack>
      )}
      {corrections.map((one) => (
        <VStack key={one.id} gap={0}>
          <Text>{`${t('findings.rootCause')}: ${one.rootCause}`}</Text>
          <Text>{`${t('findings.correction')}: ${one.correction}`}</Text>
          {one.prevention && <Text>{`${t('findings.prevention')}: ${one.prevention}`}</Text>}
        </VStack>
      ))}
    </VStack>
  );
}

function LastControl({ item, onAssign }: { item: LastControlItem; onAssign: () => void }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { state, procedure, previousId, inspection, findings, finishedAt, cancelReason, canAssign, work } = item;
  return (
    <VStack gap={2}>
      <HStack gap={2} wrap="wrap">
        <LastControlBadge state={state} />
        {previousId && <Badge variant="neutral" label={t('checks.repeated')} />}
      </HStack>
      <Text>{`${t('checks.inspector')}: ${inspection ? inspection.assigneeName ?? t('workPage.formerMember') : t('checks.nobodyYet')}`}</Text>
      {inspection && <Link href={inspectionAddress(inspection.id)}>{t('checks.openForm', { form: procedure.title })}</Link>}
      <Text type="supporting" color="secondary">{`${t('checks.finishedAt')}: ${dateTime(finishedAt)}`}</Text>
      {cancelReason && <Text>{t('checks.cancelledBecause', { reason: cancelReason })}</Text>}
      {findings.map((finding) => <Finding key={finding.id} finding={finding} />)}
      {canAssign && (
        <HStack>
          <Button label={t('checks.assignNamed', { work: `${work.number} ${work.title}` })} onClick={onAssign}>{t('checks.assign')}</Button>
        </HStack>
      )}
    </VStack>
  );
}

/** The last controls of a piece of work, the repeated ones too. Most work has none, and then nothing is shown. */
export function WorkLastControls({ workOrder: { id } }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const [assigned, setAssigned] = useState<LastControlItem | null>(null);
  const { data, error } = useLastControlsOf(id);
  useFocusAfter(assigned !== null);
  if (!error && !data?.length) {
    return null;
  }

  return (
    <SettingsGroup title={t('checks.lastControl')} help={t('checks.lastControlHelp')}>
      <ProblemBanner error={error} />
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('checks.lastControl')}>
          {data.map((item) => (
            <ListItem key={item.id} label={item.procedure.title} description={<LastControl item={item} onAssign={() => setAssigned(item)} />} />
          ))}
        </List>
      )}
      <Notice />
      {assigned && <AssignControlDialog item={assigned} onClose={() => setAssigned(null)} />}
    </SettingsGroup>
  );
}
