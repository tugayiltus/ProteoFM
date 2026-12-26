import { useState } from 'react';
import { sendOnce } from '../api/sendOnce';

/**
 * Creates one record from one open form, however often the person tries and whatever was measured again in between.
 * A second try finds the record of the first one, and the form says that it was already sent.
 */
export function useCreateOnce() {
  const [form] = useState(() => crypto.randomUUID());
  const [isAlreadySent, setIsAlreadySent] = useState(false);
  /** Gives the id of the new record, or null when an earlier try had created it. */
  const create = async (send: (headers: Record<string, string>) => Promise<{ id: string }>) => {
    const created: string[] = [];
    await sendOnce(['form', form], async (headers) => {
      const { id } = await send(headers);
      created.push(id);
    });
    const [id] = created;
    setIsAlreadySent(id === undefined);
    return id ?? null;
  };
  return { isAlreadySent, create };
}
