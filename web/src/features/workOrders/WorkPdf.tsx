import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { PdfMailDialog } from './PdfMailDialog';
import type { WorkOrderDetails } from './workOrders';

/** The work order as a PDF. Whoever sees the work can download it, and whoever plans at the site can send it. */
export function WorkPdf({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t, i18n } = useTranslation();
  const account = useSignedIn();
  const orgId = useOrgId();
  const [isSending, setIsSending] = useState(false);
  const [sentTo, setSentTo] = useState<number | null>(null);
  const { id, number, facilityId } = workOrder;
  const file = useMutation({
    mutationFn: async () => {
      const call = api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/pdf', {
        params: { path: { orgId, id }, query: { language: i18n.language } }, parseAs: 'blob',
      });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `${number}.pdf`);
      saveFile(content, name);
      return name;
    },
  });
  return (
    <SettingsGroup title={t('workPage.pdf')} help={t('workPage.pdfHelp')}>
      <ProblemBanner error={file.error} />
      {file.isSuccess && <Done text={t('reports.saved', { name: file.data })} />}
      {sentTo !== null && <Done text={t('workPage.pdfAccepted', { count: sentTo })} />}
      <HStack gap={2} wrap="wrap">
        <Button label={t('workPage.downloadPdf')} isLoading={file.isPending} onClick={() => file.mutate()} />
        {isAllowedIn(account, 'ManageWorkOrders', facilityId) && (
          <Button
            label={t('workPage.mailPdf')}
            onClick={() => {
              setSentTo(null);
              setIsSending(true);
            }}
          />
        )}
      </HStack>
      {isSending && <PdfMailDialog workOrder={workOrder} onSent={setSentTo} onClose={() => setIsSending(false)} />}
    </SettingsGroup>
  );
}
