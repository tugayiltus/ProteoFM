import { Heading } from '@astryxdesign/core/Heading';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE } from '../../shell/useAddressFilter';

interface Props {
  title: string;
  actions?: ReactNode;
  /** The text when there is nothing. */
  none: string;
  data: { items: readonly unknown[]; total: number } | undefined;
  error: Error | null;
  page: number;
  onPage: (page: number) => void;
  /** The table. It is shown only when there are rows. */
  children: ReactNode;
}

/** One table of a measurement with its title and its pages. */
export function HistoryPart({ title, actions, none, data, error, page, onPage, children }: Props) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <HStack gap={3} justify="between" wrap="wrap">
        <Heading level={2}>{title}</Heading>
        {actions}
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text>{none}</Text>}
      {data && data.items.length > 0 && children}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: title })} page={page} onChange={onPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
    </VStack>
  );
}
