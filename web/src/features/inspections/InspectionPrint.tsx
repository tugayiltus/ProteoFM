import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { LOCALES } from '../../i18n';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { useOrgId } from '../assets/assets';

/** The inspection as a PDF, in the language of whoever will read it. */
export function InspectionPrint({ id }: { id: string }) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const [language, setLanguage] = useState(i18n.language);
  const file = useMutation({
    mutationFn: async () => {
      const call = api.GET('/api/v1/orgs/{orgId}/inspections/{id}/pdf', {
        params: { path: { orgId, id }, query: { language } }, parseAs: 'blob',
      });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `${id}.pdf`);
      saveFile(content, name);
      return name;
    },
  });
  return (
    <SettingsGroup title={t('workPage.pdf')} help={t('inspections.printHelp')}>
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
