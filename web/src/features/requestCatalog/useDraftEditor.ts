import { useMutation } from '@tanstack/react-query';
import { useMemo, useRef, useState } from 'react';
import { isConflict } from '../../api/queries';
import { useReadDraft, useServiceChanges, type ServiceDraft } from './catalog';
import { textOf, type FormDefinition } from './form';

/**
 * The form as it is being edited, and what the server knows of it. Saving never overwrites the work of somebody else in silence:
 * a draft with other content becomes a conflict, and the person decides about it.
 */
export function useDraftEditor(id: string, start: ServiceDraft) {
  const readDraft = useReadDraft(id);
  const { saveDraft, refresh } = useServiceChanges(id);
  const [saved, setSaved] = useState(start);
  const [definition, setDefinition] = useState(start.definition);
  /** The draft of somebody else that keeps the own one from being saved. */
  const [theirs, setTheirs] = useState<ServiceDraft | null>(null);
  /** What was sent last. The server can have it although its answer was lost. */
  const sent = useRef<string | null>(null);
  const savedText = useMemo(() => textOf(saved.definition), [saved]);
  const isUnsaved = useMemo(() => definition !== saved.definition && textOf(definition) !== savedText, [definition, saved, savedText]);

  const save = useMutation({
    mutationFn: async ({ mine, version, known }: { mine: FormDefinition; version: number; known: string }) => {
      const text = textOf(mine);
      const own = [known, text, sent.current];
      sent.current = text;
      /** Sends the draft. Null means that the server has the draft of somebody else. */
      const send = async (from: number, isLastTry: boolean): Promise<ServiceDraft | null> => {
        try {
          return await saveDraft(from, mine);
        } catch (error) {
          if (!isConflict(error)) {
            throw error;
          }

          const found = await readDraft();
          const foundText = textOf(found.definition);
          if (foundText === text) {
            return found;
          }

          if (!own.includes(foundText)) {
            setTheirs(found);
            return null;
          }

          // Only the version has moved, for example because the settings were changed. Nobody loses anything.
          if (isLastTry) {
            throw error;
          }

          return send(found.version, true);
        }
      };
      const answer = await send(version, false);
      if (answer) {
        setTheirs(null);
        setSaved(answer);
        await refresh();
      }

      return answer !== null;
    },
  });
  const put = (next: ServiceDraft) => {
    setSaved(next);
    setDefinition(next.definition);
    setTheirs(null);
  };
  /** What was typed while the newer draft was on its way stays. */
  const meet = (next: ServiceDraft) => {
    if (!isUnsaved) {
      put(next);
    } else if (textOf(next.definition) === savedText) {
      setSaved(next);
    } else {
      setTheirs(next);
    }
  };
  const readAgain = useMutation({ mutationFn: readDraft, onSuccess: meet });
  const send = (version: number) => save.mutate({ mine: definition, version, known: savedText });
  return {
    saved,
    definition,
    change: (next: FormDefinition) => {
      if (!save.isPending) {
        save.reset();
      }

      setDefinition(next);
    },
    isUnsaved,
    save: () => send(saved.version),
    isSaving: save.isPending,
    isSaved: save.data === true && !isUnsaved,
    error: save.error ?? readAgain.error,
    theirs,
    keepEditing: () => setTheirs(null),
    overwrite: () => theirs && send(theirs.version),
    takeTheirs: () => theirs && put(theirs),
    /** After somebody else was faster while nothing was unsaved: the newer draft takes the place of the old one. */
    readAgain: () => readAgain.mutate(),
  };
}
