import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, placeName } from '../assets/assets';
import { isCleaned, useRoundSteps, VERDICTS, type RoundDetails } from './rounds';

/** The word of the supervisor about a round that ended. It is said once. */
export function CheckDialog({ round, onChecked, onClose }: { round: RoundDetails; onChecked: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { refresh, check } = useRoundSteps(round.id);
  const cleaned = round.checkpoints.filter(isCleaned);
  const form = useForm({
    initial: { verdict: '', reason: '', checkpointIds: '' },
    required: ({ verdict }) => (verdict === 'CleanAgain' ? ['verdict', 'checkpointIds', 'reason'] : ['verdict']),
    submit: async ({ verdict, reason, checkpointIds }) => {
      const chosen = oneOf(VERDICTS, verdict);
      if (chosen) {
        const isAgain = chosen === 'CleanAgain';
        await check({ verdict: chosen, reason: isAgain ? reason.trim() : null, checkpointIds: isAgain ? checkpointIds.split(' ') : [] });
        onChecked();
      }
    },
  });
  const verdict = form.field('verdict');
  const places = form.field('checkpointIds');
  return (
    <EditDialog
      title={t('cleaningRounds.check')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RadioList
            label={t('cleaningRounds.verdict')}
            value={verdict.value}
            onChange={verdict.onChange}
            isRequired
            {...(verdict.status && { status: verdict.status })}
          >
            {VERDICTS.filter((one) => one === 'Accepted' || cleaned.length > 0).map((one) => (
              <RadioListItem key={one} value={one} label={t(`cleaningRounds.verdicts.${one}`)} description={t(`cleaningRounds.verdictHelp.${one}`)} />
            ))}
          </RadioList>
          {verdict.value === 'CleanAgain' && (
            <>
              <CheckboxList
                label={t('cleaningRounds.again')}
                value={places.value.split(' ').filter(Boolean)}
                onChange={(ids) => places.onChange(ids.join(' '))}
                isRequired
                {...(places.status && { status: places.status })}
              >
                {cleaned.map(({ stop }) => <CheckboxListItem key={stop.id} value={stop.id} label={`${stop.position}. ${placeName(stop.path)}`} />)}
              </CheckboxList>
              <TextArea {...form.field('reason')} label={t('approvals.reason')} />
            </>
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
