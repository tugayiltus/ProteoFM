import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { DELIVERIES_ADDRESS } from './schedules';

/** The name of a file that came without one. */
const UNNAMED_FILE = 'report';

/** The page behind the link in the mail. It asks the server nothing before the button is pressed, and never says what a closed link held. */
export default function ReportRunPage() {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const account = useSignedIn();
  const { runId = '' } = useParams();
  const file = useMutation({
    mutationFn: async () => {
      const call = api.GET('/api/v1/orgs/{orgId}/report-runs/{id}/file', {
        params: { path: { orgId, id: runId }, query: { language: i18n.language } }, parseAs: 'blob',
      });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, UNNAMED_FILE);
      saveFile(content, name);
      return name;
    },
  });
  return (
    <Page title={t('reportRun.title')}>
      <VStack gap={4}>
        <Text>{t('reportRun.help')}</Text>
        <ProblemBanner error={file.error} texts={{ not_found: t('reportRun.notYours'), 'auth.forbidden': t('reportRun.noRight') }} />
        <HStack>
          <Button label={t('reportRun.download')} variant="primary" isLoading={file.isPending} onClick={() => file.mutate()} />
        </HStack>
        {file.data && <Done text={t('reports.saved', { name: file.data })} />}
        {isAllowedSomewhere(account, 'ViewReports') && <Text><Link href={DELIVERIES_ADDRESS}>{t('reportRun.all')}</Link></Text>}
      </VStack>
    </Page>
  );
}
