import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useOrgId, useAsset } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { contentAddress } from '../files/files';
import { useMemberName } from '../members/members';
import { StepVideo } from './StepVideo';
import { isOfType, type Field } from './definition';
import type { FileItem, FilePlace } from './procedureFiles';
import { readOriginal, type ReadPart } from './readPart';
import { isWebAddress } from './webAddress';

const PICTURE_STYLE = { width: '100%', height: 'auto' } as const;

interface FileProps { place: FilePlace; id: string; label: string; files: FileItem[] }

/** A file of a step. One that is not checked, or that is gone, says so instead. */
function StepFile({ place, id, label, files }: FileProps) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const file = files.find((one) => one.id === id);
  if (!file) {
    return <Text color="secondary">{t('procedures.contents.lostFile')}</Text>;
  }

  if (place === 'document' || file.scanState !== 'Clean') {
    return <FileLink file={file} />;
  }

  return place === 'video' ? <StepVideo key={id} file={file} /> : <img src={contentAddress(orgId, id)} alt={label} loading="lazy" style={PICTURE_STYLE} />;
}

function Responsible({ field: { responsibleId, responsibleRole } }: { field: Field }) {
  const { t } = useTranslation();
  const name = useMemberName(responsibleId ?? null);
  const who = responsibleRole ? t(`members.${responsibleRole}`) : responsibleId && (name ?? t('procedures.contents.unknownPerson'));
  return who ? <Text type="supporting">{`${t('procedures.part.responsible')}: ${who}`}</Text> : null;
}

function StepAsset({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, isPending } = useAsset(id);
  const name = data ? `${data.name} (${data.code})` : t(isPending ? 'common.loading' : 'procedures.contents.unknownAsset');
  return <Text type="supporting">{`${t('procedures.part.asset')}: ${name}`}</Text>;
}

/** What a step shows beside its question. Without contents there is nothing. */
export function StepContents({ field, files, read = readOriginal }: { field: Field; files: FileItem[]; read?: ReadPart }) {
  const { t } = useTranslation();
  const { id, webAddress, documentId, videoId, assetId, responsibleId, responsibleRole } = field;
  const label = read(id, 'label', field.label).text;
  const note = field.note && read(id, 'note', field.note);
  return (
    <VStack gap={2}>
      {isOfType(field, 'picture') && <StepFile place="picture" id={field.fileId} label={label} files={files} />}
      {note && <Text style={{ whiteSpace: 'pre-wrap' }}><span lang={note.lang}>{note.text}</span></Text>}
      {webAddress && (
        <VStack>
          {isWebAddress(webAddress)
            ? <Link href={webAddress} isExternalLink referrerPolicy="no-referrer" style={{ overflowWrap: 'anywhere' }}>{webAddress}</Link>
            : <Text>{webAddress}</Text>}
          <Text type="supporting" color="secondary">{t('procedures.contents.leaves')}</Text>
        </VStack>
      )}
      {documentId && <StepFile place="document" id={documentId} label={label} files={files} />}
      {videoId && <StepFile place="video" id={videoId} label={label} files={files} />}
      {(responsibleId || responsibleRole) && <Responsible field={field} />}
      {assetId && <StepAsset id={assetId} />}
    </VStack>
  );
}
