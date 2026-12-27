import { useState } from 'react';
import type { components } from '../../api/schema';
import type { ReadPart } from '../procedures/readPart';
import { useReadings } from './reading';

type Version = Pick<components['schemas']['PublishedProcedureDetail'], 'versionId' | 'title' | 'description'>;

/**
 * The texts of a published procedure in the language of the reader. It counts as a safety instruction, so only what a person
 * approved takes the place of the original. Until a translation is here, and after an error, every text is the original.
 * Without a version, because it is still being loaded, nothing is asked for.
 */
export function useInstruction(version: Version | undefined) {
  const [isOriginal, setIsOriginal] = useState(false);
  const { items, retry } = useReadings('Instruction', version
    ? [{ id: version.versionId, texts: { title: version.title, description: version.description } }]
    : []);
  const approved = new Map(items.filter(({ state, texts }) => state === 'Reviewed' && texts).map((item) => [item.partId, item]));
  const read: ReadPart = (partId, name, original) => {
    const item = isOriginal ? undefined : approved.get(partId);
    const text = item?.original[name] === original ? item.texts?.[name] : undefined;
    return text === undefined ? { text: original, lang: items[0]?.sourceLanguage } : { text, lang: item?.language };
  };
  return { read, items, retry, hasApproved: approved.size > 0, isOriginal, setIsOriginal };
}
