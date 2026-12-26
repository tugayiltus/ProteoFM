import type { TFunction } from 'i18next';

/** Some answers name a record without saying whether it is a sample. */
interface Named { name: string; isSample?: boolean | undefined }

/** The name of a record where only text fits, for example in a picker. A sample says that it is one. */
export const sampleName = (t: TFunction, { name, isSample = false }: Named) => (isSample ? t('samples.named', { name }) : name);

/** A record as a choice of a selector. */
export const namedOption = (t: TFunction, record: Named & { id: string }) => ({ value: record.id, label: sampleName(t, record) });
