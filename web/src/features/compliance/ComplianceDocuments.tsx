import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';

type DocumentItem = components['schemas']['ComplianceDocumentItem'];
type Source = { workOrderId: string } | { inspectionId: string };

const documentRoot = (orgId: string) => ['orgs', orgId, 'compliance-documents'] as const;

/** What a person can do with one record: load it, ask for it again, or read why it stays closed. */
function Actions({ item: { id, number, storedAt, canOpen, canRetry } }: { item: DocumentItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const params = { path: { orgId, id } };
  const file = useMutation({
    mutationFn: async () => {
      const call = api.GET('/api/v1/orgs/{orgId}/compliance-documents/{id}', { params, parseAs: 'blob' });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `${number}.pdf`);
      saveFile(content, name);
      return name;
    },
  });
  const retry = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/orgs/{orgId}/compliance-documents/{id}/retry', { params })),
    onSettled: () => client.invalidateQueries({ queryKey: documentRoot(orgId) }),
  });
  useFocusAfter(retry.isPending);
  if (!canOpen) {
    return <Text>{t('problem.compliance_document_hidden_content')}</Text>;
  }

  return (
    <VStack gap={2}>
      <ProblemBanner error={file.error ?? retry.error} />
      {file.isSuccess && <Done text={t('reports.saved', { name: file.data })} />}
      {!storedAt && <Text>{t(canRetry ? 'compliance.failed' : 'compliance.waiting')}</Text>}
      <HStack gap={2} wrap="wrap">
        {storedAt && <Button label={t('compliance.download', { number })} isLoading={file.isPending} onClick={() => file.mutate()} />}
        {canRetry && <Button label={t('compliance.retry', { number })} isLoading={retry.isPending} onClick={() => retry.mutate()} />}
      </HStack>
    </VStack>
  );
}

/** The records of approved maintenance or of a handed-in inspection, the newest first. Without a record there is nothing to show. */
export function ComplianceDocuments({ source }: { source: Source }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const orgId = useOrgId();
  const [page, setPage] = useState(1);
  const query = { ...source, page, pageSize: PAGE_SIZE };
  const { data, error } = useQuery({
    queryKey: [...documentRoot(orgId), query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/compliance-documents', { params: { path: { orgId }, query }, signal }))
    ),
    placeholderData: keepPreviousData,
  });
  if (!error && !data?.total) {
    return null;
  }

  return (
    <SettingsGroup title={t('compliance.title')} help={t('compliance.help')}>
      <ProblemBanner error={error} />
      {data && data.items.length > 0 && (
        <List hasDividers aria-label={t('compliance.title')}>
          {data.items.map((item) => (
            <ListItem
              key={item.id}
              label={t('procedures.versionNumber', { number: item.number })}
              description={(
                <VStack gap={2}>
                  <Text color="secondary">
                    {t('compliance.approved', { name: item.approvedByName ?? t('workPage.formerMember'), when: dateTime(item.approvedAt) })}
                  </Text>
                  {item.previousId && <Text color="secondary">{t('compliance.follows', { number: item.number - 1 })}</Text>}
                  <Actions item={item} />
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('compliance.pages')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </SettingsGroup>
  );
}
