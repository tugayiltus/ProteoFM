import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useLinkOpenings, type ResultLinkItem } from './results';

/** When one link was used, and whether the page was read or the PDF was taken. */
export function LinkOpenings({ link: { id, recipientName }, onClose }: { link: ResultLinkItem; onClose: () => void }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useLinkOpenings(id, page);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    // The menu that opened this part gives the focus back to its button first.
    const timer = setTimeout(() => heading.current?.focus());
    return () => clearTimeout(timer);
  }, []);
  const title = t('resultLinks.openingsOf', { name: recipientName });
  return (
    <Card padding={4}>
      <VStack gap={3}>
        <Heading level={4} accessibilityLevel={3} ref={heading} tabIndex={-1}>{title}</Heading>
        <ProblemBanner error={error} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {data?.total === 0 && <Text color="secondary">{t('resultLinks.neverOpened')}</Text>}
        {data && data.items.length > 0 && (
          <List hasDividers aria-label={title}>
            {data.items.map((opening) => (
              <ListItem key={opening.id} label={dateTime(opening.openedAt)} description={<Text type="supporting">{t(`resultLinks.kind.${opening.kind}`)}</Text>} />
            ))}
          </List>
        )}
        {data && data.total > PAGE_SIZE && (
          <Pagination label={title} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
        )}
        <HStack><Button label={t('join.close')} onClick={onClose} /></HStack>
      </VStack>
    </Card>
  );
}
