import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { problemText } from '../../shell/problemText';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { ReviewForm } from './ReviewForm';
import { fieldsOf, languageName, MOST_REVIEWS, reviewKey, type TranslationItem } from './translations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 200;
const KIND_WIDTH = 140;
const STATE_WIDTH = 200;
const ACTION_WIDTH = 100;
/** Enough of a text to recognize it. */
const LONGEST_START = 100;

type Row = TranslationItem & { rowId: string } & Record<string, unknown>;

const isSame = (one: TranslationItem, other: TranslationItem) => one.translationId === other.translationId;

function startOf({ original }: TranslationItem) {
  const text = original[fieldsOf(original)[0]?.name ?? ''] ?? '';
  return text.length > LONGEST_START ? `${text.slice(0, LONGEST_START)}…` : text;
}

function Waiting({ items, isLocked, onOpen }: { items: readonly TranslationItem[]; isLocked: boolean; onOpen: (item: TranslationItem) => void }) {
  const { t } = useTranslation();
  return (
    <RecordTable<Row>
      aria-label={t('translations.tab.review')}
      data={items.map((item) => ({ ...item, rowId: item.translationId ?? item.partId }))}
      idKey="rowId"
      columns={[
        {
          key: 'original', header: t('translations.original'), width: proportional(2, { minWidth: TEXT_WIDTH }),
          renderCell: (item) => <Text><span lang={item.sourceLanguage}>{startOf(item)}</span></Text>,
        },
        {
          key: 'kind', header: t('translations.what'), width: proportional(1, { minWidth: KIND_WIDTH }),
          renderCell: ({ kind, language }) => (
            <VStack gap={0}>
              <Text>{t(`translations.kind.${kind}`)}</Text>
              <Text type="supporting">{languageName(t, language)}</Text>
            </VStack>
          ),
        },
        {
          key: 'state', header: t('translations.state'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: ({ code }) => <Text>{code ? problemText(t, code) : t('translations.waits')}</Text>,
        },
        {
          key: 'action', header: t('members.actions'), width: proportional(1, { minWidth: ACTION_WIDTH }),
          renderCell: (item) => (
            <Button label={t('translations.openName', { text: startOf(item) })} variant="ghost" isDisabled={isLocked} onClick={() => onOpen(item)}>
              {t('translations.open')}
            </Button>
          ),
        },
      ]}
    />
  );
}

/** The translations that wait for a person, with the original beside each. */
export function ReviewTab() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const [open, setOpen] = useState<TranslationItem | null>(null);
  const [isApproved, setIsApproved] = useState(false);
  const { data, error } = useQuery({
    queryKey: reviewKey(orgId),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/translations/review', { params: { path: { orgId } }, signal })),
  });
  const refresh = () => client.invalidateQueries({ queryKey: reviewKey(orgId) });
  useFocusAfter(open !== null);

  // What cannot be read now may have been taken away. Only the open form stays through a lost connection, for what was typed.
  const items = error ? undefined : data;
  const isReadable = !error || isPassing(error);
  return (
    <>
      <Text type="supporting">{t('translations.reviewTabHelp')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {isApproved && <Done text={t('translations.approved')} />}
      {open && isReadable && (
        <ReviewForm
          key={open.translationId}
          item={items?.find((item) => isSame(item, open)) ?? open}
          isGone={items !== undefined && !items.some((item) => isSame(item, open))}
          onApproved={() => {
            setOpen(null);
            setIsApproved(true);
            void refresh();
          }}
          onReload={() => void refresh()}
          onClose={() => setOpen(null)}
        />
      )}
      {items?.length === 0 && <EmptyState title={t('translations.noReviews')} description={t('translations.noReviewsHelp')} headingLevel={2} />}
      {items && items.length > 0 && (
        <Waiting
          items={items} isLocked={open !== null}
          onOpen={(item) => {
            setIsApproved(false);
            setOpen(item);
          }}
        />
      )}
      {items?.length === MOST_REVIEWS && <Text type="supporting">{t('translations.oldest', { number: MOST_REVIEWS })}</Text>}
    </>
  );
}
