import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { TranslatedText } from '../translations/TranslatedText';
import { CommentDialog } from './CommentDialog';
import { useComments, useUnconfirmedComment } from './commentQueries';
import type { WorkOrderDetails } from './workOrders';

/** What people wrote about the work. Whoever sees the work can read and write, whatever its state is. */
export function Comments({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [page, setPage] = useState(1);
  const [isWriting, setIsWriting] = useState(false);
  const { data, error } = useComments(workOrder.id, page);
  const [unconfirmed] = useUnconfirmedComment(workOrder.id);
  useFocusAfter(isWriting);
  const sources = data?.items.map(({ id, text }) => ({ id, texts: { text } })) ?? [];
  return (
    <SettingsGroup title={t('workPage.comments')} help={t('workPage.commentsHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('workPage.noComments')}</Text>}
      {data && data.items.length > 0 && (
        <List hasDividers aria-label={t('workPage.comments')}>
          {data.items.map(({ id, authorName, text, mentions, createdAt }) => (
            <ListItem
              key={id}
              label={authorName ?? t('workPage.formerMember')}
              description={(
                <VStack gap={1}>
                  <Text color="secondary">{dateTime(createdAt)}</Text>
                  <TranslatedText kind="Comment" shown="text" source={{ id, texts: { text } }} all={sources} />
                  {mentions.length > 0 && <Text color="secondary">{t('workPage.mentioned', { names: mentions.join(', ') })}</Text>}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('workPage.commentPages')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
      {unconfirmed && !isWriting && (
        <Banner
          status="warning"
          container="card"
          title={t('workPage.commentUnconfirmed')}
          endContent={<Button label={t('fieldWork.sendAgain')} onClick={() => setIsWriting(true)} />}
        />
      )}
      {!unconfirmed && <HStack><Button label={t('workPage.addComment')} onClick={() => setIsWriting(true)} /></HStack>}
      {isWriting && <CommentDialog workOrder={workOrder} onSaved={() => setPage(1)} onClose={() => setIsWriting(false)} />}
    </SettingsGroup>
  );
}
