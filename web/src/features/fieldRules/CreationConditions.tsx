import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { problemText } from '../../shell/problemText';
import { PositionProblemBanner } from './PositionProblemBanner';
import type { Creation } from './creation';
import { useDetailOf } from './fieldRules';
import { measurePosition, type Position } from './position';

type CreationCondition = components['schemas']['CreationCondition'];

function PlaceField({ position, onChange }: { position: Position | null; onChange: (position: Position) => void }) {
  const { t } = useTranslation();
  const measure = useMutation({ mutationFn: measurePosition, onSuccess: onChange });
  return (
    <>
      <PositionProblemBanner error={measure.error} />
      <HStack>
        <Button label={t(position ? 'fieldRules.measureAgain' : 'fieldRules.measurePlace')} isLoading={measure.isPending} onClick={() => measure.mutate()} />
      </HStack>
      {position && <Text role="status" type="supporting">{t('fieldRules.placeMeasured', { accuracy: Math.ceil(position.accuracyMeters) })}</Text>}
    </>
  );
}

function CreationField({ condition: { id, kind, subject, target, radiusMeters }, creation, refusal }: {
  condition: CreationCondition;
  creation: Creation;
  refusal: string | undefined;
}) {
  const { t } = useTranslation();
  const detail = useDetailOf()({ kind, subject, target, radiusMeters });
  const isDeclared = kind === 'DocumentRead' || kind === 'VideoWatched';
  return (
    <VStack gap={2} role="group" aria-label={t(`fieldRules.kind.${kind}`)}>
      <Text weight="semibold">{t(`fieldRules.kind.${kind}`)}</Text>
      {detail && <Text type="supporting" color="secondary">{detail}</Text>}
      {isDeclared && (
        <CheckboxInput
          label={t(kind === 'DocumentRead' ? 'fieldRules.haveRead' : 'fieldRules.haveWatched')}
          value={creation.given.declared.includes(id)}
          onChange={(checked) => creation.declare(id, checked)}
        />
      )}
      {kind === 'Place' && <PlaceField position={creation.given.position} onChange={creation.place} />}
      {!isDeclared && <Text type="supporting" color="secondary">{t('fieldRules.checkedOnSend')}</Text>}
      {refusal && <Banner status="error" container="card" title={problemText(t, refusal)} />}
    </VStack>
  );
}

/** The conditions for new work inside its form. A type without rules shows nothing. */
export function CreationConditions({ creation, error }: { creation: Creation; error: unknown }) {
  const { t } = useTranslation();
  const { conditions } = creation;
  const refusals = error instanceof ApiError ? error.fields : {};
  return (
    <>
      <ProblemBanner error={creation.error} />
      {conditions.length > 0 && (
        <SettingsGroup title={t('fieldRules.conditionsFor', { stage: t('fieldRules.stage.Create') })} help={t('fieldRules.creationHelp')}>
          {conditions.map((condition) => (
            <CreationField key={condition.id} condition={condition} creation={creation} refusal={refusals[condition.id]?.[0]} />
          ))}
        </SettingsGroup>
      )}
    </>
  );
}
