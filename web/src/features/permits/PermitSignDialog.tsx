import { Banner } from '@astryxdesign/core/Banner';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { SignatureField, type Signature } from '../evidence/SignatureField';
import { pictureOfName, pictureOfSignature } from '../evidence/signaturePicture';
import { useUploadForProof, withOwnName } from '../fieldRules/conditions';
import { permitTypeName, useIsOnline, usePermitSteps, type PermitDetails } from './permits';

interface Props { permit: PermitDetails; step: 'Approve' | 'HandBack'; onSaved: () => void; onClose: () => void }

/** The approver signs the permit, or the crew signs that the place is safe again. Without a connection nobody can sign. */
export function PermitSignDialog({ permit, step, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const isOnline = useIsOnline();
  // The signature counts for what the person has read, also when the page behind it is read again.
  const [{ item, version }] = useState(permit);
  const { approve, handBack, refresh } = usePermitSteps(item.id);
  const upload = useUploadForProof(item.workOrderId);
  const [signature, setSignature] = useState<Signature | null>(null);
  const [isAsked, setIsAsked] = useState(false);
  const [note, setNote] = useState('');
  // A second try sends the same picture, so the work never gets two.
  const [pictures] = useState(() => new WeakMap<Signature, File>());
  const save = useMutation({
    mutationFn: async (signed: Signature) => {
      const picture = pictures.get(signed)
        ?? withOwnName(await (signed.kind === 'typed' ? pictureOfName(signed.name) : pictureOfSignature(signed.strokes)));
      pictures.set(signed, picture);
      const body = { version, fileId: await upload(picture), note: note.trim() || null };
      await (step === 'Approve' ? approve(body) : handBack(body));
      onSaved();
    },
  });
  const names = { type: permitTypeName(t, item.type), number: item.workOrderNumber };
  return (
    <EditDialog
      title={t(`permits.actions.${step}`)}
      subtitle={item.workOrderTitle}
      error={save.error}
      isUnsaved={(signature !== null || note !== '') && !save.isPending}
      isSaving={save.isPending}
      saveLabel={t(`permits.actions.${step}`)}
      {...(isOnline && { onSave: () => (signature ? save.mutate(signature) : setIsAsked(true)) })}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={save.error} />
      {!isOnline && <Banner status="warning" container="card" title={t('permits.offline')} />}
      {isAsked && !signature && <Banner status="error" container="card" title={t('permits.signFirst')} />}
      <SignatureField declaration={t(step === 'Approve' ? 'permits.approvalText' : 'permits.handBackText', names)} onChange={setSignature} />
      <TextArea label={t('permits.note')} value={note} onChange={setNote} isOptional />
    </EditDialog>
  );
}
