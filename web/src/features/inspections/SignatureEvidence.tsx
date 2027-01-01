import { VStack } from '@astryxdesign/core/Stack';
import { StatusDot } from '@astryxdesign/core/StatusDot';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { TYPED_SIGNATURE_NAME } from '../evidence/signaturePicture';
import { SIGNATURE_SIZE } from '../evidence/strokes';
import { FileLink } from '../files/FileLink';
import { contentAddress } from '../files/files';
import type { Evidence } from './inspections';

/** A signature with the words that were signed. One that the answers have overtaken stays, and says so. */
export function SignatureEvidence({ piece: { file, signature, createdByName }, zone }: { piece: Evidence; zone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const orgId = useOrgId();
  const state = t(signature?.isCurrent ? 'inspections.signature.current' : 'inspections.signature.outdated');
  return signature && (
    <VStack gap={2} role="group" aria-label={t('inspections.signature.of', { role: signature.role })}>
      <Text type="body"><StatusDot variant={signature.isCurrent ? 'success' : 'warning'} label={state} /> {state}</Text>
      {file?.scanState === 'Clean'
        ? (
          <img
            src={contentAddress(orgId, file.id)}
            alt={t('inspections.signature.of', { role: signature.role })}
            style={{ width: '100%', maxWidth: SIGNATURE_SIZE.width, height: 'auto', aspectRatio: `${SIGNATURE_SIZE.width} / ${SIGNATURE_SIZE.height}` }}
          />
        )
        : file && <FileLink file={file} />}
      {file?.name === TYPED_SIGNATURE_NAME && <Text color="secondary">{t('inspections.signature.typed')}</Text>}
      <Text>{t('inspections.signature.signed', { role: signature.role, name: createdByName ?? '–', time: dateTimeIn(zone, signature.signedAt) })}</Text>
      <Text type="supporting" color="secondary" style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{signature.declaration}</Text>
      <Text type="supporting" color="secondary">{t('evidence.signature.notQualified')}</Text>
    </VStack>
  );
}
