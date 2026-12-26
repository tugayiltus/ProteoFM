import { useMutation } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { isConflict } from '../../api/queries';
import { inOrder, textOf, useReadRouting, useRoutingChanges, type RoutingDraft, type Rule } from './routing';

/**
 * The rules as they are being edited, and what the server knows of them. When somebody else has saved in between, the own rules stay
 * on the page and the person decides.
 */
export function useRoutingEditor(start: RoutingDraft) {
  const read = useReadRouting();
  const changes = useRoutingChanges();
  const [saved, setSaved] = useState(start);
  const [rules, setRules] = useState(() => inOrder(start.rules));
  /** The rules of somebody else that keep the own ones from being saved. */
  const [theirs, setTheirs] = useState<RoutingDraft | null>(null);
  /** What was sent last. The server can have it although its answer was lost. */
  const sent = useRef<string | null>(null);
  const isUnsaved = textOf(rules) !== textOf(saved.rules);

  const put = (next: RoutingDraft) => {
    setSaved(next);
    setRules(inOrder(next.rules));
    setTheirs(null);
  };

  const save = useMutation({
    mutationFn: async (version: number) => {
      const known = textOf(saved.rules);
      const send = async (from: number, isLastTry: boolean): Promise<RoutingDraft | null> => {
        try {
          return await changes.save(from, rules);
        } catch (error) {
          if (!isConflict(error)) {
            throw error;
          }

          const found = await read();
          const foundText = textOf(found.rules);
          // The answer to the last try was lost, but the rules have arrived.
          if (foundText === textOf(rules) || foundText === sent.current) {
            return found;
          }

          // Only the version has moved, because somebody has published the same rules.
          if (foundText === known && !isLastTry) {
            return send(found.version, true);
          }

          setTheirs(found);
          return null;
        }
      };
      const next = await send(version, false);
      sent.current = textOf(rules);
      if (next) {
        setSaved(next);
        setTheirs(null);
        await changes.refresh();
      }

      return next !== null;
    },
  });
  const publish = useMutation({
    mutationFn: async () => {
      try {
        put(await changes.publish(saved.version));
        await changes.refresh();
        return true;
      } catch (error) {
        if (isConflict(error)) {
          put(await read());
        }

        throw error;
      }
    },
  });
  const isBusy = save.isPending || publish.isPending;
  return {
    saved,
    rules,
    change: (next: Rule[]) => {
      if (!isBusy) {
        save.reset();
        publish.reset();
      }

      setRules(next);
    },
    isUnsaved,
    isBusy,
    save: () => {
      publish.reset();
      save.mutate(saved.version);
    },
    isSaving: save.isPending,
    isSaved: save.data === true && !isUnsaved,
    publish: () => {
      save.reset();
      publish.mutate();
    },
    isPublishing: publish.isPending,
    isPublished: publish.data === true && !isUnsaved,
    error: save.error ?? publish.error,
    theirs,
    keepEditing: () => setTheirs(null),
    overwrite: () => theirs && save.mutate(theirs.version),
    takeTheirs: () => theirs && put(theirs),
  };
}
