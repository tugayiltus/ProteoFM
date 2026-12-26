import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { ApprovalStep } from './approvals';

function StepLines({ step: { openedAt, dueAt, decidedAt, decision, reason, transfers } }: { step: ApprovalStep }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return (
    <VStack gap={0}>
      {transfers.map(({ fromName, toName, actorName, passedOnAt, reason: why }) => (
        <Text key={passedOnAt} type="supporting" color="secondary">
          {t('approvals.passedOn', { time: dateTime(passedOnAt), actor: actorName, from: fromName, to: toName, reason: why })}
        </Text>
      ))}
      <Text type="supporting" color="secondary">
        {decidedAt
          ? t(decision === 'Rejected' ? 'approvals.stepRejected' : 'approvals.stepApproved', { time: dateTime(decidedAt) })
          : openedAt ? t('approvals.stepOpen', { time: dateTime(openedAt) }) : t('approvals.stepLater')}
      </Text>
      {!decidedAt && dueAt && <Text type="supporting" color="secondary">{t('approvals.dueAt', { time: dateTime(dueAt) })}</Text>}
      {reason && <Text type="supporting">{t('approvals.stepReason', { reason })}</Text>}
    </VStack>
  );
}

/** Who has to agree, one after the other, and what each of them has said. */
export function ApprovalSteps({ steps }: { steps: readonly ApprovalStep[] }) {
  const { t } = useTranslation();
  return (
    <List aria-label={t('approvals.steps')} listStyle="decimal" density="compact">
      {steps.map((step) => <ListItem key={step.id} label={step.approverName} description={<StepLines step={step} />} />)}
    </List>
  );
}
