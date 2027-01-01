import { Button } from '@astryxdesign/core/Button';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useMemo, useState, type FormEvent, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, MAX_FILE_SIZE, SOUND_TYPES, useFileSize } from '../files/files';
import { MentionPicker } from './MentionPicker';
import { SoundDraft } from './SoundDraft';
import { EMPTY_DRAFT, MOST_FILES, useAddFile, useDraft, useRemoveFile, type Draft } from './outgoing';

/** What the server keeps of one message. */
const LONGEST_TEXT = 2000;

function WorkPicker({ value, onChange }: { value: Entry | null; onChange: (work: Entry | null) => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId }, query } }));
    return items.map(({ id, number, title }) => ({ id, label: `${number} ${title}` }));
  }, [orgId]);
  return (
    <RecordPicker
      label={t('messages.work')}
      placeholder={t('messages.findWork')}
      none={t('messages.noWork')}
      find={find}
      value={value}
      onChange={onChange}
      status={undefined}
    />
  );
}

interface FilesProps {
  files: Draft['files'];
  onChange: (change: (files: Draft['files']) => Draft['files']) => void;
  /** Counts the files on their way to the server. */
  onLoading: (change: (count: number) => number) => void;
  onRecording: (isWaiting: boolean) => void;
}

function Files({ files, onChange, onLoading, onRecording }: FilesProps) {
  const { t } = useTranslation();
  const writeSize = useFileSize();
  const adding = useAddFile();
  const removing = useRemoveFile();
  useFocusAfter(removing.isPending);
  const add = async (file: File) => {
    onLoading((count) => count + 1);
    try {
      const added = await adding.mutateAsync(file);
      onChange((now) => [...now, added]);
    } finally {
      onLoading((count) => count - 1);
    }
  };
  const isRoom = files.length < MOST_FILES;
  return (
    <VStack gap={4}>
      <ProblemBanner error={removing.error} />
      {files.length > 0 && (
        <List aria-label={t('messages.files')} density="compact" hasDividers>
          {files.map(({ id, name }) => (
            <ListItem
              key={id}
              label={name}
              endContent={(
                <Button
                  label={t('messages.removeFile', { name })}
                  variant="ghost"
                  isDisabled={removing.isPending}
                  onClick={() => removing.mutate(id, { onSuccess: () => onChange((now) => now.filter((file) => file.id !== id)) })}
                >
                  {t('common.remove')}
                </Button>
              )}
            />
          ))}
        </List>
      )}
      {!isRoom && <Text color="secondary">{t('messages.enoughFiles', { most: MOST_FILES })}</Text>}
      <Upload
        label={t('messages.chooseFile')}
        help={t('messages.fileHelp', { size: writeSize(MAX_FILE_SIZE) })}
        accept={`${DOCUMENT_TYPES},${SOUND_TYPES}`}
        send={add}
        isOffered={isRoom}
      />
      {isRoom && <SoundDraft add={add} onWaiting={onRecording} />}
    </VStack>
  );
}

/** Writes a message. What is written stays when the person looks at another page meanwhile. */
export function Composer({ conversationId, onSend, field }: { conversationId: string; onSend: (draft: Draft) => void; field: RefObject<HTMLTextAreaElement | null> }) {
  const { t } = useTranslation();
  const [draft, change] = useDraft(conversationId);
  const [isEmpty, setIsEmpty] = useState(false);
  const [isNaming, setIsNaming] = useState(false);
  const [loading, setLoading] = useState(0);
  const [isRecording, setIsRecording] = useState(false);
  const { text, people, files, work } = draft;
  const isTooLong = text.trim().length > LONGEST_TEXT;
  /** What the message would leave behind if it went now. */
  const missing = loading > 0 ? t('messages.fileLoading') : isRecording ? t('messages.recordingWaits') : null;
  const set = (part: Partial<Draft>) => {
    setIsEmpty(false);
    change((now) => ({ ...now, ...part }));
  };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    field.current?.focus();
    if (missing) {
      return;
    }

    if (text.trim() === '' && files.length === 0) {
      setIsEmpty(true);
    } else if (!isTooLong) {
      onSend(draft);
      change(() => EMPTY_DRAFT);
    }
  };
  const problem = isEmpty ? t('messages.nothing') : isTooLong ? t('messages.tooLong', { most: LONGEST_TEXT }) : null;
  return (
    <VStack gap={4}>
      <form onSubmit={submit}>
        <VStack gap={3}>
          <TextArea
            ref={field}
            label={t('messages.text')}
            value={text}
            onChange={(next) => set({ text: next })}
            {...(problem && { status: { type: 'error', message: problem } })}
          />
          {missing && <Text role="status">{missing}</Text>}
          <HStack hAlign="end"><Button type="submit" variant="primary" label={t('messages.send')} isDisabled={missing !== null} /></HStack>
        </VStack>
      </form>
      <Collapsible trigger={files.length > 0 ? t('messages.addedFiles', { count: files.length }) : t('messages.addFiles')} defaultIsOpen={false}>
        <Files
          files={files}
          onChange={(next) => {
            setIsEmpty(false);
            change((now) => ({ ...now, files: next(now.files) }));
          }}
          onLoading={setLoading}
          onRecording={setIsRecording}
        />
      </Collapsible>
      <Collapsible
        trigger={people.length > 0 ? t('messages.addedPeople', { count: people.length }) : t('messages.addPeople')}
        isOpen={isNaming}
        onOpenChange={setIsNaming}
      >
        {isNaming && <MentionPicker conversationId={conversationId} chosen={people} onChange={(chosen) => set({ people: chosen })} />}
      </Collapsible>
      <Collapsible trigger={work ? t('messages.addedWork', { work: work.label }) : t('messages.addWork')} defaultIsOpen={false}>
        <WorkPicker value={work} onChange={(chosen) => set({ work: chosen })} />
      </Collapsible>
    </VStack>
  );
}
