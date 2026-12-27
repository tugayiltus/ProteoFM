import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { fileNameOf } from '../../shell/fileName';
import { useOrgId } from '../assets/assets';
import { PdfDownload } from './PdfDownload';

/** The inspection as a PDF, in the language of whoever will read it. */
export function InspectionPrint({ id }: { id: string }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  return (
    <PdfDownload
      help={t('inspections.printHelp')}
      read={async (language) => {
        const call = api.GET('/api/v1/orgs/{orgId}/inspections/{id}/pdf', {
          params: { path: { orgId, id }, query: { language } }, parseAs: 'blob',
        });
        return { content: await unwrap<Blob>(call), name: fileNameOf((await call).response, `${id}.pdf`) };
      }}
    />
  );
}
