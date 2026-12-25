import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { EscalateDialog } from './EscalateDialog';
import type { WorkOrderDetails } from './workOrders';

/** When the work needed attention: because a promised time ran out, or because a person said so. */
export function Escalations({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const [isOpen, setIsOpen] = useState(false);
  useFocusAfter(isOpen);
  const { escalations, canEscalate, timeZone } = workOrder;
  // An open dialog stays when the work changes behind it, because it explains why it was refused.
  if (escalations.length === 0 && !canEscalate && !isOpen) {
    return null;
  }

  return (
    <SettingsGroup title={t('escalations.title')} help={t('workOrders.dueHelp', { zone: timeZone })}>
      {escalations.length === 0 && <Text color="secondary">{t('workPage.noEscalations')}</Text>}
      {escalations.length > 0 && (
        <List hasDividers aria-label={t('escalations.title')}>
          {escalations.map(({ id, level, reason, actorName, createdAt }) => (
            <ListItem
              key={id}
              label={level === null ? t('workPage.escalatedBy', { name: actorName ?? t('workPage.formerMember') }) : t('workPage.levelReached', { level })}
              description={(
                <VStack gap={1}>
                  <Text color="secondary">{dateTimeIn(timeZone, createdAt)}</Text>
                  {reason && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{reason}</Text>}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {canEscalate && <HStack><Button label={t('workPage.escalate')} onClick={() => setIsOpen(true)} /></HStack>}
      {isOpen && <EscalateDialog workOrder={workOrder} onClose={() => setIsOpen(false)} />}
    </SettingsGroup>
  );
}
