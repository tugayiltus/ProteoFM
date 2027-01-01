import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useOrgId } from '../assets/assets';
import { PhotoMarks } from '../evidence/PhotoMarks';
import { MOST_MARKS, toData, type PhotoMark } from '../evidence/markData';
import type { Mark } from '../evidence/marks';
import { pictureWithMarks } from '../evidence/pictures';
import { useMarkPending, type MarkPending } from './usePending';

interface Props {
  photo: { id: string; name: string };
  /** Adds the picture with the marks and gives the id of the copy. */
  add: (file: File) => Promise<string | undefined>;
  /** Keeps the marks of that copy as data, for whoever cannot see the picture. */
  keep: (copy: string, marks: PhotoMark[]) => Promise<unknown>;
  /** Takes a copy back that arrived without its marks. */
  remove: (copy: string) => Promise<unknown>;
  onPending: MarkPending;
  onClose: () => void;
}

const NO_MARKS: readonly Mark[] = [];

/** Draws on a photo and adds the result as a second picture. The photo itself stays as it is. */
export function PhotoDrawing({ photo: { id, name }, add, keep, remove, onPending, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [marks, setMarks] = useState(NO_MARKS);
  const [isAsking, setIsAsking] = useState(false);
  // The same marks give the same file again, so that the server knows a second try.
  const made = useRef<{ marks: readonly Mark[]; file: File; copy?: string | undefined } | null>(null);
  const photo = useQuery({
    queryKey: ['photo', orgId, id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/files/{id}/content', { params: { path: { orgId, id } }, parseAs: 'blob', signal })),
  });
  const takeBack = async () => {
    if (made.current?.copy) {
      await remove(made.current.copy);
      made.current = null;
    }
  };
  const save = useMutation({
    mutationFn: async (original: Blob) => {
      if (made.current?.marks !== marks) {
        await takeBack();
        made.current = { marks, file: await pictureWithMarks(original, marks, name) };
      }

      // A picture that has arrived is not sent again when only its marks are missing.
      made.current.copy ??= await add(made.current.file);
      if (made.current.copy) {
        await keep(made.current.copy, toData(marks));
      }
    },
    onSuccess: onClose,
  });
  const cancel = useMutation({ mutationFn: takeBack, onSuccess: onClose, onSettled: () => setIsAsking(false) });
  useMarkPending(onPending, `marks:${id}`, marks.length > 0);
  return (
    <VStack gap={3}>
      <ProblemBanner error={photo.error ?? cancel.error ?? save.error} />
      <Unconfirmed error={save.error} />
      {photo.isPending && <Spinner label={t('common.loading')} />}
      {photo.data && <PhotoMarks photo={photo.data} name={name} onChange={setMarks} />}
      {marks.length > MOST_MARKS && <Text>{t('inspections.evidence.tooManyMarks', { most: MOST_MARKS })}</Text>}
      <HStack gap={2} wrap="wrap">
        {photo.data && (
          <Button
            label={t('inspections.evidence.saveMarks')}
            variant="primary"
            isDisabled={marks.length === 0 || marks.length > MOST_MARKS || cancel.isPending}
            isLoading={save.isPending}
            onClick={() => save.mutate(photo.data)}
          />
        )}
        <Button
          label={t('common.cancel')}
          isDisabled={save.isPending}
          isLoading={cancel.isPending}
          onClick={() => (marks.length > 0 ? setIsAsking(true) : cancel.mutate())}
        />
      </HStack>
      <AlertDialog
        isOpen={isAsking}
        onOpenChange={setIsAsking}
        title={t('inspections.evidence.discardMarks')}
        description={t('inspections.evidence.discardMarksQuestion')}
        actionLabel={t('inspections.evidence.discardMarks')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={cancel.isPending}
        onAction={() => cancel.mutate()}
      />
    </VStack>
  );
}
