import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { THRESHOLD_COLORS, useAmount, useObligationSteps, type ObligationDetails, type ThresholdItem } from './environment';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

function Threshold({ threshold, unit }: { threshold: ThresholdItem; unit: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmount();
  const { least, most, basis, state, isCurrent, writtenBy, writtenAt, decidedBy, decidedAt, refusalReason } = threshold;
  return (
    <VStack gap={1}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={THRESHOLD_COLORS[state]} label={t(`environment.limitStates.${state}`)} />
        {isCurrent && <Badge variant="success" label={t('environment.isCurrent')} />}
      </HStack>
      {least !== null && <Text>{`${t('environment.least')}: ${amount(least, unit)}`}</Text>}
      {most !== null && <Text>{`${t('environment.most')}: ${amount(most, unit)}`}</Text>}
      <Text style={WRITTEN}>{`${t('environment.basis')}: ${basis}`}</Text>
      <Text type="supporting">{`${t('workOrders.enteredBy')}: ${writtenBy ?? t('workPage.formerMember')}, ${dateTime(writtenAt)}`}</Text>
      {decidedAt && <Text type="supporting">{`${t('environment.decidedBy')}: ${decidedBy ?? t('workPage.formerMember')}, ${dateTime(decidedAt)}`}</Text>}
      {refusalReason && <Text style={WRITTEN}>{`${t('approvals.reason')}: ${refusalReason}`}</Text>}
    </VStack>
  );
}

interface Props { obligation: ObligationDetails; onAdd: () => void; onRefuse: (threshold: ThresholdItem) => void; onSaved: (hasSaved: boolean) => void }

/** Every limit that the organization has set, the refused ones too. Only one at a time waits for its approval. */
export function Thresholds({ obligation: { item, thresholds, canChange }, onAdd, onRefuse, onSaved }: Props) {
  const { t } = useTranslation();
  const { approveThreshold, refresh } = useObligationSteps(item.id);
  const amount = useAmount();
  const [asked, setAsked] = useState<string | null>(null);
  const approve = useMutation({
    mutationFn: approveThreshold, onMutate: () => onSaved(false), onSuccess: () => onSaved(true), onSettled: () => setAsked(null),
  });
  const draft = thresholds.find(({ state }) => state === 'Draft');
  const canDecide = draft?.canDecide === true;
  // The decision takes its own buttons away, whoever made it.
  useFocusAfter(canDecide);
  const reload = async () => {
    await refresh();
    approve.reset();
  };
  // The offer of the current version goes away with the error.
  useFocusAfter(isConflict(approve.error));
  const values = draft && [
    ...(draft.least === null ? [] : [`${t('environment.least')}: ${amount(draft.least, item.unit)}`]),
    ...(draft.most === null ? [] : [`${t('environment.most')}: ${amount(draft.most, item.unit)}`]),
  ].join(', ');
  return (
    <SettingsGroup title={t('environment.limits')} help={t('environment.limitsHelp')}>
      <ProblemBanner
        error={approve.error}
        endContent={isConflict(approve.error) ? <Button label={t('common.reload')} onClick={() => void reload()} /> : undefined}
      />
      <Unconfirmed error={approve.error} />
      {!thresholds.some(({ isCurrent }) => isCurrent) && <Text>{t('environment.noLimits')}</Text>}
      {thresholds.length > 0 && (
        <List aria-label={t('environment.limits')} hasDividers>
          {thresholds.map((one) => (
            <ListItem key={one.id} label={t('environment.limitNumber', { number: one.number })} description={<Threshold threshold={one} unit={item.unit} />} />
          ))}
        </List>
      )}
      {draft && !canDecide && <Text>{t('environment.otherPerson')}</Text>}
      {draft && canDecide && (
        <HStack gap={2} wrap="wrap">
          <Button label={t('environment.approveLimit')} variant="primary" onClick={() => setAsked(draft.id)} />
          <Button label={t('environment.refuseLimit')} onClick={() => onRefuse(draft)} />
          <AlertDialog
            isOpen={asked === draft.id}
            onOpenChange={() => setAsked(null)}
            title={t('environment.approveLimit')}
            description={t('environment.approveLimitQuestion', { values })}
            actionLabel={t('environment.approveLimit')}
            actionVariant="primary"
            cancelLabel={t('common.cancel')}
            isActionLoading={approve.isPending}
            onAction={() => approve.mutate(draft.id)}
          />
        </HStack>
      )}
      {canChange && !draft && <HStack><Button label={t('environment.newLimit')} onClick={onAdd} /></HStack>}
    </SettingsGroup>
  );
}
