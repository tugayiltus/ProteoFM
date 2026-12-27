import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict, isPassing } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { measurePosition, PositionError, type Position, type PositionProblem } from '../fieldRules/position';
import { useRefreshWorkforce } from '../workforce/workforce';
import type { VisitItem, VisitStep } from './fieldService';
import { useVisitChanges } from './useVisitChanges';

/** What became of a step, and why no position went with it although the person wanted that. */
export interface StepOutcome { step: VisitStep; problem: PositionProblem | null; isPositionLeftOut: boolean }

interface Taken { position: Position | null; problem: PositionProblem | null }

/** Measures once. The step does not depend on the place, so a refusal is an answer like any other. */
async function takePosition(): Promise<Taken> {
  try {
    return { position: await measurePosition(), problem: null };
  } catch (error) {
    if (error instanceof PositionError) {
      return { position: null, problem: error.reason };
    }

    throw error;
  }
}

/** Says that the person has arrived or has finished. The browser is asked for the place only when the person ticks the box and presses the button. */
export function VisitStepForm({ visit, step, onSending, onDone }: {
  visit: VisitItem; step: VisitStep;
  /** The form goes away with its step, so the page has to know when that happens. */
  onSending: (isSending: boolean) => void;
  onDone: (outcome: StepOutcome) => void;
}) {
  const { t } = useTranslation();
  const { arrive, finish } = useVisitChanges();
  const refresh = useRefreshWorkforce();
  const [isWanted, setIsWanted] = useState(false);
  // After a lost connection the next try has to be the same request, so the place is not measured again.
  const taken = useRef<Taken | null>(null);
  const { id, version } = visit;
  const form = useForm({
    initial: { note: '' },
    submit: async ({ note }) => {
      onSending(true);
      try {
        const place = taken.current ?? (isWanted ? await takePosition() : { position: null, problem: null });
        taken.current = place;
        const { position, problem } = place;
        const saved = await (step === 'Arrive'
          ? arrive(id, { version, position })
          : finish(id, { version, note: note.trim() || null, position }));
        onDone({ step, problem, isPositionLeftOut: position !== null && saved !== null && saved.keptPositions?.includes(step) !== true });
      } catch (error) {
        if (!isPassing(error)) {
          taken.current = null;
        }

        throw error;
      } finally {
        onSending(false);
      }
    },
  });
  return (
    <VStack gap={4}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner
        error={form.error}
        endContent={isConflict(form.error) ? <Button label={t('common.reload')} onClick={() => void refresh()} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={4}>
          {step === 'Finish' && <TextArea {...form.field('note')} label={t('fieldService.visitNote')} description={t('fieldService.finishHelp')} />}
          <CheckboxInput
            label={t('fieldService.givePosition')}
            description={t('fieldService.givePositionHelp')}
            value={isWanted}
            onChange={(next: boolean) => {
              taken.current = null;
              setIsWanted(next);
            }}
          />
          <HStack>
            <Button type="submit" size="lg" variant="primary" label={t(`fieldService.step.${step}`)} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </VStack>
  );
}

/** The step is saved, with or without a position. A missing position is no failure, so it is only told. */
export function StepOutcomeBanners({ outcome: { step, problem, isPositionLeftOut } }: { outcome: StepOutcome }) {
  const { t } = useTranslation();
  return (
    <>
      <Banner role="status" status="success" container="card" title={t(`fieldService.stepSaved.${step}`)} />
      {problem && <Banner role="status" status="info" container="card" title={t(`fieldService.withoutPosition.${problem}`)} />}
      {isPositionLeftOut && <Banner role="status" status="info" container="card" title={t('fieldService.positionLeftOut')} />}
    </>
  );
}
