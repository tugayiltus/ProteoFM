import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { FileInput } from '@astryxdesign/core/FileInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useEffect, useEffectEvent, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../../i18n';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { DeviceProblemBanner } from '../fieldRules/DeviceProblemBanner';
import { LONGEST_MINUTES, useRecording } from '../fieldRules/useRecording';
import { MAX_FILE_SIZE, SOUND_TYPES } from '../files/files';
import { Sound } from '../messages/Sound';
import type { RecordedWords, Transcript } from './recording';

/** What became of the recording, and what the person does next. */
function Outcome({ transcript: { state, machineText } }: { transcript: Transcript }) {
  const { t } = useTranslation();
  if (state === 'Waiting') {
    return <Text role="status">{t('recording.waiting')}</Text>;
  }

  if (state === 'Done' && machineText) {
    return <Banner role="status" status="info" container="card" title={t('recording.machineWrote')} description={t('recording.readFirst')} />;
  }

  return (
    <Banner
      role="status" status="warning" container="card"
      title={t(`recording.${state === 'Done' ? 'Empty' : state}`)} description={t('recording.writeYourself')}
    />
  );
}

/** Lets a person speak instead of typing. The words of the machine go to the form, where the person reads and corrects them. */
export function RecordedWordsField({ words, categoryId, needsCategory, onWords }: {
  words: RecordedWords;
  categoryId: string | null;
  /** Whether the form asks for a category. Only with one does the server know whether it may listen. */
  needsCategory: boolean;
  onWords: (text: string) => void;
}) {
  const { t } = useTranslation();
  const { sound, isKept, transcript, upload, discard, newWords } = words;
  const recording = useRecording(words.setSound);
  const button = useRef<HTMLButtonElement>(null);
  const take = useEffectEvent((text: string) => {
    onWords(text);
    words.markTaken();
  });
  useEffect(() => {
    if (newWords) {
      take(newWords);
    }
  }, [newWords]);
  // Every step takes away the button that was pressed last. The focus goes on to the one that stands in its place.
  useFocusAfter(recording.isOpening, button);
  useFocusAfter(recording.isRecording, button);
  useFocusAfter(sound !== null, button);
  useFocusAfter(isKept, button);
  const isLocked = needsCategory && !categoryId;
  return (
    <VStack gap={3}>
      <Text weight="semibold">{t('recording.title')}</Text>
      <Text type="supporting" color="secondary">{t('recording.help')}</Text>
      <DeviceProblemBanner device="microphone" error={recording.error} />
      <ProblemBanner error={upload.error} texts={{ 'file.type': t('recording.wrongType') }} />
      <ProblemBanner error={transcript.error ?? discard.error} />
      {recording.isRecording && <Text role="status">{t('fieldRules.recording', { minutes: LONGEST_MINUTES })}</Text>}
      {sound && <Sound key={sound.name} name={sound.name} read={() => Promise.resolve(sound)} />}
      {transcript.data && <Outcome transcript={transcript.data} />}
      {sound && !isKept && (
        <>
          <Selector
            label={t('recording.language')}
            value={words.language}
            options={LOCALES.map((locale) => ({ value: locale, label: t(`language.${locale}`) }))}
            onChange={(language: string) => words.setLanguage(language)}
          />
          {isLocked && <Text>{t('recording.categoryFirst')}</Text>}
        </>
      )}
      {!sound && !recording.isRecording && (
        <>
          {!recording.isPossible && <Text color="secondary">{t('recording.cannotRecord')}</Text>}
          <FileInput
            label={t('recording.file')}
            description={t('recording.fileHelp')}
            accept={SOUND_TYPES}
            maxSize={MAX_FILE_SIZE}
            value={null}
            onChange={(chosen) => words.setSound(Array.isArray(chosen) ? chosen[0] ?? null : chosen)}
          />
        </>
      )}
      <HStack gap={3} wrap="wrap">
        {recording.isRecording && <Button ref={button} variant="primary" label={t('messages.stopRecording')} onClick={recording.stop} />}
        {sound && !isKept && (
          <Button
            ref={button} label={t('recording.write')} isDisabled={isLocked} isLoading={upload.isPending}
            onClick={() => upload.mutate({ file: sound, categoryId })}
          />
        )}
        {sound && (
          <Button
            {...(isKept && { ref: button })}
            label={t('messages.discardRecording')} variant="ghost" isDisabled={upload.isPending} isLoading={discard.isPending}
            onClick={() => discard.mutate()}
          />
        )}
        {!sound && !recording.isRecording && recording.isPossible && (
          <Button ref={button} label={t('messages.record')} isLoading={recording.isOpening} onClick={() => void recording.start()} />
        )}
      </HStack>
    </VStack>
  );
}
