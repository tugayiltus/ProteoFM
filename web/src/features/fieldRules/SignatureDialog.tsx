import { Banner } from '@astryxdesign/core/Banner';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { SignatureField, type Signature } from '../evidence/SignatureField';
import { pictureOfName, pictureOfSignature } from '../evidence/signaturePicture';
import { useRefreshWorkOrders, type WorkOrderDetails } from '../workOrders/workOrders';
import { useRecordCondition, useUploadForProof, withOwnName } from './conditions';

interface Props { workOrder: WorkOrderDetails; conditionId: string; onClose: () => void }

/** The person who reported the problem signs on the device of the technician. */
export function SignatureDialog({ workOrder: { id, number, title }, conditionId, onClose }: Props) {
  const { t } = useTranslation();
  const refresh = useRefreshWorkOrders();
  const upload = useUploadForProof(id);
  const { prove } = useRecordCondition(id, conditionId);
  const [signature, setSignature] = useState<Signature | null>(null);
  const [isAsked, setIsAsked] = useState(false);
  // A second try sends the same picture, so the work never gets two.
  const [pictures] = useState(() => new WeakMap<Signature, File>());
  const save = useMutation({
    mutationFn: async (signed: Signature) => {
      const picture = pictures.get(signed)
        ?? withOwnName(await (signed.kind === 'typed' ? pictureOfName(signed.name) : pictureOfSignature(signed.strokes)));
      pictures.set(signed, picture);
      await prove({ fileId: await upload(picture) });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('fieldRules.takeSignature')}
      subtitle={title}
      error={save.error}
      isUnsaved={signature !== null && !save.isPending}
      isSaving={save.isPending}
      onSave={() => (signature ? save.mutate(signature) : setIsAsked(true))}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={save.error} />
      {isAsked && !signature && <Banner status="error" container="card" title={t('fieldRules.signFirst')} />}
      <SignatureField declaration={t('fieldRules.signedText', { number, title })} onChange={setSignature} />
    </EditDialog>
  );
}
