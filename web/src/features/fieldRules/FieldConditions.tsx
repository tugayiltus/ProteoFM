import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { problemText } from '../../shell/problemText';
import { useDates } from '../../shell/useDates';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { ConditionAction } from './ConditionAction';
import { DecisionDialog, type Decision } from './DecisionDialog';
import { canFulfil, isOver, REPEATABLE, stagesAhead, useFieldConditions, type FieldConditionItem } from './conditions';
import { useDetailOf } from './fieldRules';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

type State = 'released' | 'met' | 'uncertain' | 'open';
const STATE_COLORS = { released: 'info', met: 'success', uncertain: 'warning', open: 'neutral' } as const satisfies Record<State, string>;

const isUncertain = ({ place }: FieldConditionItem) => place?.outcome === 'Uncertain' && place.isAccepted === null;

function stateOf(condition: FieldConditionItem): State {
  if (condition.isReleased) {
    return 'released';
  }

  return condition.isMet ? 'met' : isUncertain(condition) ? 'uncertain' : 'open';
}

function PlaceFacts({ place }: { place: NonNullable<FieldConditionItem['place']> }) {
  const { t, i18n } = useTranslation();
  const { dateTime } = useDates();
  const { measuredAt, distanceMeters, accuracyMeters } = place;
  // Rounded up, so that nobody reads a better accuracy than the device gave.
  const write = (meters: number) => new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 0 }).format(Math.ceil(meters));
  return (
    <>
      {/* The server deletes the numbers after the days that the rule names. The outcome stays. */}
      {measuredAt !== null && distanceMeters !== null && accuracyMeters !== null && (
        <Text type="supporting" color="secondary">
          {t('fieldRules.measuredAt', { time: dateTime(measuredAt), distance: write(distanceMeters), accuracy: write(accuracyMeters) })}
        </Text>
      )}
      {place.isAccepted && <Text type="supporting" color="secondary">{t('fieldRules.placeAccepted')}</Text>}
    </>
  );
}

function Condition({ workOrder, condition }: { workOrder: WorkOrderDetails; condition: FieldConditionItem }) {
  const { t } = useTranslation();
  const detail = useDetailOf()(condition);
  const [decision, setDecision] = useState<Decision | null>(null);
  const state = stateOf(condition);
  const isPast = isOver(workOrder);
  const { kind, isMet, refusal, source, place, releaseReason } = condition;
  // Nobody decides about work of their own. The server refuses it too.
  const canDecide = workOrder.canEdit && !workOrder.canWork && !isMet && !isPast;
  const decide = (name: Decision) => <Button label={t(`fieldRules.decision.${name}`)} onClick={() => setDecision(name)} />;
  return (
    <VStack gap={2} role="group" aria-label={t(`fieldRules.kind.${kind}`)}>
      <HStack gap={2} wrap="wrap" vAlign="center">
        <Text weight="semibold">{t(`fieldRules.kind.${kind}`)}</Text>
        {(isMet || !isPast) && <Badge variant={STATE_COLORS[state]} label={t(`fieldRules.state.${state}`)} />}
      </HStack>
      {detail && <Text type="supporting" color="secondary">{detail}</Text>}
      {!isMet && !isPast && refusal && <Text role="status">{problemText(t, refusal)}</Text>}
      {!isMet && !isPast && kind === 'SolutionNote' && <Text type="supporting" color="secondary">{t('fieldRules.solutionLater')}</Text>}
      {!isMet && !isPast && kind === 'Evidence' && <Text type="supporting" color="secondary">{t('fieldRules.evidenceBelow')}</Text>}
      {place && <PlaceFacts place={place} />}
      {source === 'NotProven' && <Text type="supporting">{t('fieldRules.sourceNotProven')}</Text>}
      {releaseReason && <Text type="supporting" color="secondary" style={WRITTEN}>{t('fieldRules.releasedBecause', { reason: releaseReason })}</Text>}
      <ConditionAction
        workOrder={workOrder}
        condition={condition}
        isOffered={canFulfil(workOrder, condition.stage) && !condition.isReleased && (!isMet || (REPEATABLE.includes(kind) && !place?.isAccepted))}
      />
      {canDecide && (
        <HStack gap={3} wrap="wrap">
          {isUncertain(condition) && decide('accept')}
          {isUncertain(condition) && decide('refuse')}
          {decide('release')}
        </HStack>
      )}
      {decision && <DecisionDialog workOrder={workOrder} condition={condition} decision={decision} onClose={() => setDecision(null)} />}
    </VStack>
  );
}

/** What the rules of the work type still ask for, stage by stage. Work without rules shows nothing. */
export function FieldConditions({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { data, error } = useFieldConditions(workOrder.id);
  const stages = stagesAhead(workOrder)
    .map((stage) => ({ stage, conditions: (data ?? []).filter((condition) => condition.stage === stage) }))
    .filter(({ conditions }) => conditions.length > 0);
  return (
    <>
      <ProblemBanner error={error} />
      {stages.map(({ stage, conditions }) => (
        <SettingsGroup
          key={stage}
          title={t('fieldRules.conditionsFor', { stage: t(`fieldRules.stage.${stage}`) })}
          help={t(`fieldRules.stageHelp.${stage}`)}
        >
          {conditions.map((condition) => <Condition key={condition.id} workOrder={workOrder} condition={condition} />)}
        </SettingsGroup>
      ))}
    </>
  );
}
