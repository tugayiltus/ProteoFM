import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../../i18n';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { saveFile } from '../../shell/saveFile';

interface Props {
  help: string;
  /** Reads the PDF in this language, with the name of its file. */
  read: (language: string) => Promise<{ content: Blob; name: string }>;
}

/** A PDF in the language of whoever will read it. */
export function PdfDownload({ help, read }: Props) {
  const { t, i18n } = useTranslation();
  const [language, setLanguage] = useState(i18n.language);
  const file = useMutation({
    mutationFn: async () => {
      const { content, name } = await read(language);
      saveFile(content, name);
      return name;
    },
  });
  return (
    <SettingsGroup title={t('workPage.pdf')} help={help}>
      <ProblemBanner error={file.error} />
      {file.isSuccess && <Done text={t('reports.saved', { name: file.data })} />}
      <HStack gap={2} wrap="wrap" vAlign="end">
        <Selector
          label={t('inspections.printLanguage')}
          value={language}
          options={LOCALES.map((value) => ({ value, label: t(`language.${value}`) }))}
          onChange={setLanguage}
        />
        <Button label={t('workPage.downloadPdf')} isLoading={file.isPending} onClick={() => file.mutate()} />
      </HStack>
    </SettingsGroup>
  );
}
