import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { MAX_FILE_SIZE } from '../files/files';
import { FILE_TYPES, type FieldOf } from './definition';

type FileField = FieldOf<'photo'> | FieldOf<'signature'> | FieldOf<'sound'> | FieldOf<'file'>;

const MEGABYTE = 1024 * 1024;

/** The part of a content type after the stroke, as people know it: PDF, JPEG, MP4. */
const nameOf = (contentType: string) => contentType.slice(contentType.indexOf('/') + 1).toUpperCase();

/** Which files answer the field, and how large one may be. */
export function FileRules({ field, onChange }: { field: FileField; onChange: (field: FileField) => void }) {
  const { t } = useTranslation();
  const offered: readonly string[] = FILE_TYPES[field.type ?? 'file'];
  const types = [...offered, ...field.contentTypes.filter((type) => !offered.includes(type))];
  return (
    <VStack gap={4}>
      <CheckboxList label={t('procedures.fileTypes')} value={field.contentTypes} onChange={(contentTypes) => onChange({ ...field, contentTypes })}>
        {types.map((type) => <CheckboxListItem key={type} value={type} label={nameOf(type)} />)}
      </CheckboxList>
      <EditorNumberInput
        label={t('procedures.largestFile')}
        value={field.largestBytes / MEGABYTE}
        min={1}
        max={MAX_FILE_SIZE / MEGABYTE}
        units="MB"
        onChange={(size) => onChange({ ...field, largestBytes: Math.round(size * MEGABYTE) })}
      />
    </VStack>
  );
}
