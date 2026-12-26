import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FileLink } from '../files/FileLink';
import { TYPES_OF, type FileItem, type FilePlace } from './procedureFiles';

interface Props {
  place: FilePlace;
  /** The files of the procedure, as soon as they are read. */
  files: FileItem[] | undefined;
  value: string | null;
  onChange: (id: string | null) => void;
}

/** Chooses one file of the procedure for a step, among those that fit its place. */
export function FileChoice({ place, files, value, onChange }: Props) {
  const { t } = useTranslation();
  const types: readonly string[] = TYPES_OF[place];
  const chosen = files?.find(({ id }) => id === value);
  const offered = (files ?? []).filter((file) => types.includes(file.contentType) || file === chosen);
  return (
    <VStack gap={2}>
      <Selector
        label={t(`procedures.part.${place}`)}
        value={chosen?.id ?? null}
        placeholder={t(files && value ? 'procedures.contents.lostFile' : 'procedures.contents.noFile')}
        options={offered.map(({ id, name }) => ({ value: id, label: name }))}
        isLoading={!files}
        isRequired={place === 'picture'}
        hasClear
        onChange={onChange}
      />
      {files && offered.length === 0 && <Text type="supporting" color="secondary">{t('procedures.contents.noMatch')}</Text>}
      {chosen && <FileLink file={chosen} />}
    </VStack>
  );
}
