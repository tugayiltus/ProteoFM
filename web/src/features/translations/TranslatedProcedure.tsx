import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { components } from '../../api/schema';
import { ProcedureReading } from '../procedures/ProcedureReading';
import { InstructionNotices } from './InstructionNotices';
import { WHITE_SPACE } from './reading';
import { useInstruction } from './useInstruction';

interface Props {
  version: components['schemas']['PublishedProcedureDetail'];
}

/** A published procedure to read, in the language of the reader. */
export function TranslatedProcedure({ version }: Props) {
  const { versionId, title, description, definition } = version;
  const instruction = useInstruction(version);
  const { read } = instruction;
  const heading = read(versionId, 'title', title);
  const about = read(versionId, 'description', description);
  return (
    <VStack gap={4}>
      <InstructionNotices instruction={instruction} />
      {/* The original title stands above with the version. */}
      {heading.text !== title && <Text type="label"><span lang={heading.lang}>{heading.text}</span></Text>}
      {description && <Text style={WHITE_SPACE}><span lang={about.lang}>{about.text}</span></Text>}
      <ProcedureReading definition={definition} read={read} />
    </VStack>
  );
}
