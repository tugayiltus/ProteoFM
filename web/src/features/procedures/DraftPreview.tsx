import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { PhoneForm } from './PhoneForm';
import type { FileItem } from './procedureFiles';
import type { ProcedureDraft, ProcedureItem } from './procedures';
import { readOriginal } from './readPart';

/** The saved draft as the person on site will see it, beside the list of its fields. */
export function DraftPreview({ procedure, draft, files }: { procedure: ProcedureItem; draft: ProcedureDraft; files: FileItem[] }) {
  const { t } = useTranslation();
  const [round, setRound] = useState(0);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('procedures.preview')}</Heading>
      <Text>{t('procedures.chooseField')}</Text>
      <Text type="supporting" color="secondary">{t('procedures.previewDraftHelp')}</Text>
      <PhoneForm
        key={`${draft.version} ${round}`}
        tried={{ id: procedure.id, number: null }}
        title={{ text: procedure.title, lang: undefined }}
        definition={draft.definition}
        files={files}
        read={readOriginal}
        onRestart={() => setRound(round + 1)}
      />
    </VStack>
  );
}
