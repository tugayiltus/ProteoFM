import { useMutation } from '@tanstack/react-query';
import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { isConflict } from '../../api/queries';
import { keptWork, type WorkName } from '../../keptWork';
import type { Definition } from './definition';
import { differencesOf, textOf } from './differences';
import { useReadDraft, useRefreshProcedures, type ProcedureDraft } from './procedures';
import { useProcedureChanges } from './useProcedureChanges';
import { withPlainAddresses } from './webAddress';

/**
 * The definition as it is being edited, and what the server knows of it. Saving never overwrites the work of somebody else in silence:
 * a draft with other content becomes a conflict, and the person decides after seeing what is different.
 */
export function useDraftEditor(id: string, start: ProcedureDraft, restored: Definition | null, { organizationId, personId, what }: WorkName) {
  const readDraft = useReadDraft(id);
  const refresh = useRefreshProcedures();
  const { saveDraft } = useProcedureChanges(id);
  const [saved, setSaved] = useState(start);
  const [definition, setDefinition] = useState(restored ?? start.definition);
  /** The draft of somebody else that keeps the own one from being saved. */
  const [theirs, setTheirs] = useState<ProcedureDraft | null>(null);
  const [isReplaced, setIsReplaced] = useState(false);
  /** What stands in the editor now, for an answer that arrives while the person goes on. */
  const latest = useRef(definition);
  /** What was sent last. The server can have it although its answer was lost. */
  const sent = useRef<string | null>(null);
  const savedText = useMemo(() => textOf(saved.definition), [saved]);
  const isUnsaved = useMemo(() => definition !== saved.definition && textOf(definition) !== savedText, [definition, saved, savedText]);
  const differences = useMemo(() => (theirs ? differencesOf(definition, theirs.definition) : []), [definition, theirs]);

  // The session can end at any moment, and then nothing of this page is left. So each change is kept at once.
  useEffect(() => {
    const name = { organizationId, personId, what };
    if (isUnsaved) {
      keptWork.keep(name, { version: saved.version, base: savedText, definition });
    } else {
      keptWork.forget(name);
    }
  }, [organizationId, personId, what, isUnsaved, saved, savedText, definition]);

  const isNotKept = useSyncExternalStore(keptWork.subscribe, () => keptWork.isLost({ organizationId, personId, what }));

  const save = useMutation({
    mutationFn: async ({ mine, version, known }: { mine: Definition; version: number; known: string }) => {
      const text = textOf(mine);
      const own = [known, text, sent.current];
      /** Sends the draft. Null means that the server has the draft of somebody else. */
      const send = async (from: number, isLastTry: boolean): Promise<ProcedureDraft | null> => {
        try {
          sent.current = text;
          // Without an answer the change had arrived already, and only its new version is missing.
          return await saveDraft({ version: from, definition: mine }) ?? await readDraft();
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

          // Only the version has moved, for example because the title was changed. Nobody loses anything.
          if (isLastTry) {
            throw error;
          }

          return send(found.version, true);
        }
      };
      const answer = await send(version, false);
      if (!answer) {
        return false;
      }

      if (textOf(answer.definition) !== text) {
        setTheirs(answer);
        return false;
      }

      setTheirs(null);
      setSaved(answer);
      await refresh();
      return true;
    },
  });

  const readAgain = useMutation({
    mutationFn: async (known: Definition) => {
      const found = await readDraft();
      // What the person has typed in the meantime stays. Saving it finds the conflict.
      if (latest.current === known) {
        setIsReplaced(textOf(found.definition) !== textOf(known));
        put(found);
      }
    },
  });

  const put = (next: ProcedureDraft) => {
    latest.current = next.definition;
    setSaved(next);
    setDefinition(next.definition);
    setTheirs(null);
  };
  const send = (version: number) => {
    readAgain.reset();
    setIsReplaced(false);
    // What is sent is what the person sees from now on.
    const mine = withPlainAddresses(definition);
    latest.current = mine;
    setDefinition(mine);
    save.mutate({ mine, version, known: savedText });
  };
  return {
    saved,
    definition,
    change: (next: Definition) => {
      // The state of a save that is still running belongs to the person who waits for it.
      if (!save.isPending) {
        save.reset();
      }

      latest.current = next;
      setIsReplaced(false);
      setDefinition(next);
    },
    isUnsaved,
    isNotKept,
    save: () => send(saved.version),
    isSaving: save.isPending,
    isSaved: save.data === true && !isUnsaved,
    error: save.error ?? readAgain.error,
    differences: theirs && differences,
    keepEditing: () => setTheirs(null),
    overwrite: () => theirs && send(theirs.version),
    takeTheirs: () => theirs && put(theirs),
    /** After somebody else was faster: with nothing unsaved, the newer draft takes the place of the old one. */
    readAgain: () => {
      if (!isUnsaved) {
        readAgain.mutate(definition);
      }
    },
    isReplaced,
  };
}
