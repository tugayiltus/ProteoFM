import { Badge } from '@astryxdesign/core/Badge';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { AnswerKind, OrderUpdate } from './purchasing';

const ANSWER_COLORS = { Accepted: 'success', Declined: 'error', Shipped: 'info' } as const satisfies Record<AnswerKind, string>;

/** What the vendor has said, the latest first. */
export function AnswerList({ updates, none }: {
  /** What stands here before the first answer. */
  none: string;
  /** The vendor itself does not read where its own answer came from. */
  updates: (Pick<OrderUpdate, 'kind' | 'text' | 'expectedOn' | 'recordedAt'> & Partial<Pick<OrderUpdate, 'source' | 'orderVersion'>>)[];
}) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  return updates.length === 0 ? <Text>{none}</Text> : (
    <VStack gap={4}>
      {[...updates].sort((one, other) => other.recordedAt.localeCompare(one.recordedAt)).map(({ kind, text, expectedOn, recordedAt, source, orderVersion }) => (
        <VStack key={`${recordedAt} ${kind}`} gap={1}>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Badge variant={ANSWER_COLORS[kind]} label={t(`purchases.answers.${kind}`)} />
            <Text color="secondary">{dateTime(recordedAt)}</Text>
          </HStack>
          {expectedOn && <Text>{t('purchases.expected', { day: day(expectedOn) })}</Text>}
          {text && <Text>{text}</Text>}
          {source && orderVersion !== undefined && (
            <Text color="secondary">{t(`purchases.sources.${source}`, { number: orderVersion })}</Text>
          )}
        </VStack>
      ))}
    </VStack>
  );
}
