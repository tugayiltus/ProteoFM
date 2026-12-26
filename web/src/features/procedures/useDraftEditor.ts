import { useMutation } from '@tanstack/react-query';
import { useMemo, useState } from 'react';
import { isConflict } from '../../api/queries';
import type { Definition } from './definition';
import { differencesOf, isSame, type Difference } from './differences';
import { useReadDraft, useRefreshProcedures, type ProcedureDraft } from './procedures';
import { useProcedureChanges } from './useProcedureChanges';

/** Another person has saved the draft in the meantime. */
export interface Conflict { theirs: ProcedureDraft; differences: Difference[] }

/**
 * The draft in the editor. What the person types is kept through every refusal: a conflict only shows what is different, and
 * the person decides which draft stays.
 */
export function useDraftEditor(id: string, start: ProcedureDraft) {
  const readDraft = useReadDraft(id);
  const refresh = useRefreshProcedures();
  const { saveDraft } = useProcedureChanges(id);
  const [saved, setSaved] = useState(start);
  const [definition, setDefinition] = useState(start.definition);
  const [conflict, setConflict] = useState<Conflict | null>(null);
  const isUnsaved = useMemo(() => !isSame(definition, saved.definition), [definition, saved]);
  const save = useMutation({
    mutationFn: async ({ mine, version }: { mine: Definition; version: number }) => {
      try {
        await saveDraft({ version, definition: mine });
      } catch (error) {
        if (!isConflict(error)) {
          throw error;
        }

        const theirs = await readDraft();
        setConflict({ theirs, differences: differencesOf(mine, theirs.definition) });
        return false;
      }

      const next = await readDraft();
      setConflict(null);
      setSaved(next);
      // Whatever was typed while the draft was on its way stays, and is not saved yet.
      setDefinition((current) => (current === mine ? next.definition : current));
      await refresh();
      return true;
    },
  });
  return {
    saved,
    definition,
    change: (next: Definition) => {
      save.reset();
      setDefinition(next);
    },
    isUnsaved,
    save: () => save.mutate({ mine: definition, version: saved.version }),
    isSaving: save.isPending,
    isSaved: save.data === true && !isUnsaved,
    error: save.error,
    conflict,
    /** Closes the comparison. Nothing is saved, and the next try compares again. */
    keepEditing: () => setConflict(null),
    /** Saves the own draft over the one that was shown. A draft that has changed once more is compared again. */
    overwrite: () => conflict && save.mutate({ mine: definition, version: conflict.theirs.version }),
    takeTheirs: () => {
      if (conflict) {
        setSaved(conflict.theirs);
        setDefinition(conflict.theirs.definition);
        setConflict(null);
      }
    },
  };
}
