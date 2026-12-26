import { useEffect, useState, useSyncExternalStore } from 'react';
import { api, unwrap } from '../../api/client';
import { keptWork, type WorkName } from '../../keptWork';
import { useSignedIn } from '../../shell/useSignedIn';
import { AnswerQueue, type Drafts, type KeptDrafts } from './answerQueue';
import { useInspectionChanges } from './inspections';

const toKeep = (drafts: Drafts): KeptDrafts => Object.fromEntries(
  Object.entries(drafts).map(([fieldId, { answer, version, unconfirmed }]) => [fieldId, { answer, version, unconfirmed }]),
);

/**
 * The answers of one inspection that are on their way to the server. They stay in the tab when the session ends,
 * and are sent again when the person comes back or the network does.
 */
export function useAnswerQueue(id: string) {
  const account = useSignedIn();
  const { orgId, read, send } = useInspectionChanges(id);
  const [queue] = useState(() => new AnswerQueue({
    read,
    save: (field, version, answer) => send(['answer', field, version, answer], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/inspections/{id}/answers/{field}', {
        params: { path: { orgId, id, field } }, body: { version, answer }, headers,
      }))
    )),
  }));
  const [name] = useState<WorkName>(() => ({ organizationId: orgId, personId: account.user.id, what: `inspection:${id}` }));
  useEffect(() => {
    // Only this function writes under the name, so what it finds has the form that it wrote.
    const kept = keptWork.read(name) as KeptDrafts | null;
    const stop = queue.subscribe(() => {
      const drafts = queue.read();
      if (Object.keys(drafts).length === 0) {
        keptWork.forget(name);
      } else {
        keptWork.keep(name, toKeep(drafts));
      }
    });
    if (kept) {
      queue.restore(kept);
    }

    const retry = () => { queue.retryAll(); };
    window.addEventListener('online', retry);
    return () => {
      window.removeEventListener('online', retry);
      stop();
      queue.close();
    };
  }, [queue, name]);
  return { queue, drafts: useSyncExternalStore(queue.subscribe, queue.read), forget: () => keptWork.forget(name) };
}
