import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetChoice } from './AssetChoice';
import { FileChoice } from './FileChoice';
import { ResponsibleChoice } from './ResponsibleChoice';
import type { Field } from './definition';
import type { FileItem } from './procedureFiles';
import { limited, LONGEST } from './textLimits';
import { plainAddress } from './webAddress';

interface Props {
  field: Field;
  files: FileItem[] | undefined;
  onChange: (field: Field) => void;
}

/** What a step shows beside its question: a note, a web address, a document and a video, and who and what it is about. */
export function ContentsEditor({ field, files, onChange }: Props) {
  const { t } = useTranslation();
  const canSeeAssets = isAllowedSomewhere(useSignedIn(), 'ViewAssets');
  const address = field.webAddress ?? '';
  return (
    <VStack gap={4} role="group" aria-label={t('procedures.contents.title')}>
      <Heading level={4} accessibilityLevel={3}>{t('procedures.contents.title')}</Heading>
      <TextArea
        label={t('procedures.part.note')}
        description={t('procedures.contents.noteHelp')}
        maxLength={LONGEST.note}
        {...limited({ value: field.note ?? '', onChange: (note) => onChange({ ...field, note: note || null }) }, LONGEST.note)}
      />
      <TextInput
        type="url"
        label={t('procedures.part.webAddress')}
        description={t('procedures.contents.addressHelp')}
        value={address}
        // A part of an address leads somewhere else, so a long one is not cut.
        onChange={(webAddress) => onChange({ ...field, webAddress: webAddress || null })}
        {...(address.length > LONGEST.webAddress && {
          status: { type: 'error', message: t('procedures.contents.addressLength', { number: address.length, most: LONGEST.webAddress }) },
        })}
        onBlur={() => {
          const plain = plainAddress(address);
          if (plain !== address) {
            onChange({ ...field, webAddress: plain });
          }
        }}
      />
      <FileChoice place="document" files={files} value={field.documentId ?? null} onChange={(documentId) => onChange({ ...field, documentId })} />
      <FileChoice place="video" files={files} value={field.videoId ?? null} onChange={(videoId) => onChange({ ...field, videoId })} />
      <ResponsibleChoice field={field} onChange={onChange} />
      {(canSeeAssets || field.assetId) && (
        <AssetChoice value={field.assetId ?? null} onChange={(assetId) => onChange({ ...field, assetId })} />
      )}
    </VStack>
  );
}
