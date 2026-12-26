import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useOrgId } from '../assets/assets';
import { PhotoMarks } from '../evidence/PhotoMarks';
import type { Mark } from '../evidence/marks';
import { pictureWithMarks } from '../evidence/pictures';
import { useMarkPending, type MarkPending } from './usePending';

interface Props {
  photo: { id: string; name: string };
  send: (file: File) => Promise<unknown>;
  onPending: MarkPending;
  onClose: () => void;
}

const NO_MARKS: readonly Mark[] = [];

/** Draws on a photo and adds the result as a second picture. The photo itself stays as it is. */
export function PhotoDrawing({ photo: { id, name }, send, onPending, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [marks, setMarks] = useState(NO_MARKS);
  // The same marks give the same file again, so that the server knows a second try.
  const made = useRef<{ marks: readonly Mark[]; file: File } | null>(null);
  const photo = useQuery({
    queryKey: ['photo', orgId, id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/files/{id}/content', { params: { path: { orgId, id } }, parseAs: 'blob', signal })),
  });
  const save = useMutation({
    mutationFn: async (original: Blob) => {
      if (made.current?.marks !== marks) {
        made.current = { marks, file: await pictureWithMarks(original, marks, name) };
      }

      await send(made.current.file);
    },
    onSuccess: onClose,
  });
  useMarkPending(onPending, `marks:${id}`, marks.length > 0);
  return (
    <VStack gap={3}>
      <ProblemBanner error={photo.error ?? save.error} />
      <Unconfirmed error={save.error} />
      {photo.isPending && <Spinner label={t('common.loading')} />}
      {photo.data && <PhotoMarks photo={photo.data} name={name} onChange={setMarks} />}
      <HStack gap={2} wrap="wrap">
        {photo.data && (
          <Button
            label={t('inspections.evidence.saveMarks')}
            variant="primary"
            isDisabled={marks.length === 0}
            isLoading={save.isPending}
            onClick={() => save.mutate(photo.data)}
          />
        )}
        <Button label={t('common.cancel')} isDisabled={save.isPending} onClick={onClose} />
      </HStack>
    </VStack>
  );
}
