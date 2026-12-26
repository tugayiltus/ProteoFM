import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { Done } from '../../shell/Done';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { Upload } from '../files/Upload';
import { IMAGE_TYPES } from '../files/files';
import { useSendFile } from '../workOrders/fulfilment';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { LiveCamera } from './LiveCamera';
import { MeasurementDialog } from './MeasurementDialog';
import { PositionProblemBanner } from './PositionProblemBanner';
import { SignatureDialog } from './SignatureDialog';
import { SoundRecorder } from './SoundRecorder';
import { NO_LIVE_PICTURE, useRecordCondition, useUploadForProof, withOwnName, type FieldConditionItem } from './conditions';

const SOUND_TYPES = 'audio/mpeg,audio/mp4,audio/ogg,audio/wav';

interface Props { workOrder: WorkOrderDetails; condition: FieldConditionItem }

function PlaceAction({ workOrder, condition }: Props) {
  const { t } = useTranslation();
  const { checkPlace } = useRecordCondition(workOrder.id, condition.id);
  const check = useMutation({ mutationFn: checkPlace });
  return (
    <>
      <PositionProblemBanner error={check.error} />
      {check.isSuccess && condition.isMet && <Done text={t('fieldRules.placeConfirmed')} />}
      <Unconfirmed error={check.error} />
      <HStack>
        <Button
          size="lg"
          label={t(condition.place ? 'fieldRules.measureAgain' : 'fieldRules.confirmPlace')}
          isLoading={check.isPending}
          onClick={() => check.mutate()}
        />
      </HStack>
      <Text type="supporting" color="secondary">{t('fieldRules.placeOnce')}</Text>
    </>
  );
}

function DeclareAction({ workOrder, condition: { id, kind } }: Props) {
  const { t } = useTranslation();
  const { prove } = useRecordCondition(workOrder.id, id);
  const declare = useMutation({ mutationFn: () => prove({}) });
  return (
    <>
      <PositionProblemBanner error={declare.error} />
      <Unconfirmed error={declare.error} />
      <HStack>
        <Button
          size="lg"
          label={t(kind === 'DocumentRead' ? 'fieldRules.haveRead' : 'fieldRules.haveWatched')}
          isLoading={declare.isPending}
          onClick={() => declare.mutate()}
        />
      </HStack>
    </>
  );
}

function PictureAction({ workOrder, condition }: Props) {
  const { t } = useTranslation();
  const upload = useUploadForProof(workOrder.id);
  const { prove } = useRecordCondition(workOrder.id, condition.id);
  const [isUnproven, setIsUnproven] = useState(false);
  const addFromGallery = async (picture: File) => {
    setIsUnproven(false);
    const fileId = await upload(withOwnName(picture));
    try {
      await prove({ fileId, origin: 'Gallery' });
    } catch (error) {
      // The picture is there, and the server says that it does not replace one from the camera.
      if (!(error instanceof ApiError && error.code === NO_LIVE_PICTURE)) {
        throw error;
      }

      setIsUnproven(true);
    }
  };
  return (
    <LiveCamera
      send={async (picture) => prove({ fileId: await upload(picture), origin: 'Camera' })}
      otherwise={(
        <>
          {isUnproven && <Banner role="alert" status="warning" container="card" title={t('fieldRules.galleryNotProven')} />}
          <Upload label={t('fieldRules.fromGallery')} help={t('fieldRules.fromGalleryHelp')} accept={IMAGE_TYPES} send={addFromGallery} isRepeatable />
        </>
      )}
    />
  );
}

function SoundAction({ workOrder }: Props) {
  const { t } = useTranslation();
  const send = useSendFile(workOrder.id);
  return (
    <>
      <SoundRecorder send={send} />
      <Upload label={t('fieldRules.soundFile')} help={t('fieldRules.soundFileHelp')} accept={SOUND_TYPES} send={send} isRepeatable />
    </>
  );
}

function DialogAction({ workOrder, condition }: Props) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const close = () => setIsOpen(false);
  return (
    <>
      <HStack>
        <Button
          size="lg"
          label={t(condition.kind === 'ReporterSignature' ? 'fieldRules.takeSignature' : 'fieldRules.enterMeasurement')}
          onClick={() => setIsOpen(true)}
        />
      </HStack>
      {isOpen && condition.kind === 'ReporterSignature' && <SignatureDialog workOrder={workOrder} conditionId={condition.id} onClose={close} />}
      {isOpen && condition.quantity && (
        <MeasurementDialog workId={workOrder.id} condition={condition} quantity={condition.quantity} onClose={close} />
      )}
    </>
  );
}

const ACTIONS: Partial<Record<FieldConditionItem['kind'], typeof PlaceAction>> = {
  Place: PlaceAction,
  DocumentRead: DeclareAction,
  VideoWatched: DeclareAction,
  LivePicture: PictureAction,
  SoundRecording: SoundAction,
  ReporterSignature: DialogAction,
  FinalMeasurement: DialogAction,
};

/** What the assigned person does to fulfil a condition. Teams, persons, files and the solution have their own place in the app. */
export function ConditionAction({ workOrder, condition, isOffered }: Props & { isOffered: boolean }) {
  useFocusAfter(isOffered);
  const Action = ACTIONS[condition.kind];
  return isOffered && Action ? <VStack gap={3}><Action workOrder={workOrder} condition={condition} /></VStack> : null;
}
