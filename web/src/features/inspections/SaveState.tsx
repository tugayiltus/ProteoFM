import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Field } from '../procedures/definition';
import type { ReadPart } from '../procedures/readPart';
import type { AnswerQueue, Draft } from './answerQueue';
import type { InspectionDetails } from './inspections';
import { useAnswerText } from './useAnswerText';

interface Props {
  field: Field;
  draft: Draft | undefined;
  /** What the server has for this question. */
  saved: InspectionDetails['answers'][number] | undefined;
  queue: AnswerQueue;
  read: ReadPart;
}

/** Says whether an answer has reached the server, and what the person can do when it has not. */
export function SaveState({ field, draft, saved, queue, read }: Props) {
  const { t } = useTranslation();
  const write = useAnswerText();
  const mine = draft?.answer ? write(field, draft.answer, read) : t('inspections.noAnswer');
  if (draft?.state === 'conflict') {
    const theirs = saved?.answer ? write(field, saved.answer, read) : t('inspections.noAnswer');
    return (
      <Banner
        status="warning"
        container="card"
        title={t('inspections.conflict.title', { name: saved?.answeredByName ?? '–' })}
        description={(
          <VStack gap={2}>
            <Text>{t('inspections.conflict.theirs', { answer: theirs })}</Text>
            <Text>{t('inspections.conflict.mine', { answer: mine })}</Text>
            <HStack gap={2} wrap="wrap">
              <Button label={t('inspections.conflict.keepMine')} onClick={() => queue.keepMine(field.id, saved?.version ?? 0)} />
              <Button label={t('inspections.conflict.takeTheirs')} onClick={() => queue.drop(field.id)} />
            </HStack>
          </VStack>
        )}
      />
    );
  }

  if (draft?.state === 'failed') {
    return (
      <VStack gap={2}>
        {isPassing(draft.error)
          ? <Banner status="error" container="card" title={t('inspections.save.failed')} />
          : <ProblemBanner error={draft.error} />}
        <HStack gap={2} wrap="wrap">
          <Button label={t('inspections.save.again')} onClick={() => queue.retry(field.id)} />
          <ConfirmButton
            label={t('inspections.save.giveUp')}
            question={t('inspections.save.giveUpQuestion', { answer: mine })}
            onConfirm={() => {
              queue.drop(field.id);
              return Promise.resolve();
            }}
          />
        </HStack>
      </VStack>
    );
  }

  return (
    <Text role="status" type="supporting" color="secondary">
      {draft ? t('inspections.save.saving') : saved?.answer ? t('inspections.save.saved') : ''}
    </Text>
  );
}
