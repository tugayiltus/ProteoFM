import { Button } from '@astryxdesign/core/Button';
import { FileInput } from '@astryxdesign/core/FileInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { PhotoMarks } from '../features/evidence/PhotoMarks';
import { SignatureField, type Signature } from '../features/evidence/SignatureField';
import type { Mark } from '../features/evidence/marks';
import { pictureWithMarks } from '../features/evidence/pictures';
import { pictureOfName, pictureOfSignature } from '../features/evidence/signaturePicture';
import { Page } from '../shell/Page';
import { saveFile } from '../shell/saveFile';

/** Only for development and tests: the parts that inspections take evidence with. */
export default function EvidencePage() {
  const [photo, setPhoto] = useState<File | null>(null);
  const [marks, setMarks] = useState<readonly Mark[]>([]);
  const [signature, setSignature] = useState<Signature | null>(null);
  const save = async (making: Promise<File>) => {
    const file = await making;
    saveFile(file, file.name);
  };
  return (
    <Page title="Trial evidence">
      <VStack gap={6}>
        <FileInput
          label="Photo"
          mode="input"
          accept="image/*"
          value={photo}
          onChange={(next) => setPhoto(Array.isArray(next) ? next[0] ?? null : next)}
        />
        {photo && (
          <>
            <PhotoMarks photo={photo} name={photo.name} onChange={setMarks} />
            <HStack><Button label="Save the photo" clickAction={() => save(pictureWithMarks(photo, marks, photo.name))} /></HStack>
          </>
        )}
        <SignatureField declaration="I have checked every point of this list." onChange={setSignature} />
        <Text>{signature === null ? 'Not signed' : signature.kind === 'typed' ? `Signed by ${signature.name}` : 'Signed with a drawing'}</Text>
        {signature && (
          <HStack>
            <Button
              label="Save the signature"
              clickAction={() => save(signature.kind === 'drawn' ? pictureOfSignature(signature.strokes) : pictureOfName(signature.name))}
            />
          </HStack>
        )}
      </VStack>
    </Page>
  );
}
