import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../../i18n';
import { Done } from '../../shell/Done';
import { oneOf } from '../assets/assets';
import { OperationProblem } from './OperationProblem';
import type { OperationQuestion } from './filter';
import { OPERATION_FORMATS, useOperationFile } from './operationViews';

/** The whole view as a file, not only the page of rows, with the filter that stands above. The reader can need another language than the person here. */
export function OperationFile({ id, question, isReady }: { id: string; question: OperationQuestion; isReady: boolean }) {
  const { t, i18n } = useTranslation();
  const [chosen, setChosen] = useState<string | null>(null);
  const language = chosen ?? oneOf(LOCALES, i18n.language) ?? LOCALES[0];
  const file = useOperationFile(id, question, language);
  return (
    <VStack gap={3}>
      <HStack gap={3} wrap="wrap" vAlign="end">
        <Selector
          label={t('operationViews.language')}
          value={language}
          options={LOCALES.map((value) => ({ value, label: t(`language.${value}`) }))}
          onChange={setChosen}
        />
        {OPERATION_FORMATS.map((format) => (
          <Button
            key={format}
            label={t(`reportResult.export.${format}`)}
            onClick={() => file.mutate(format)}
            isLoading={file.isPending && file.variables === format}
            isDisabled={file.isPending || !isReady}
          />
        ))}
      </HStack>
      <OperationProblem error={file.error} />
      {file.data && <Done text={t('reports.saved', { name: file.data })} />}
    </VStack>
  );
}
