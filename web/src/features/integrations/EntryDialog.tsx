import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { problemText } from '../../shell/problemText';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { isFieldError } from '../../shell/useForm';
import { orderAddress } from '../purchasing/purchasing';
import { OutsideText } from './OutsideText';
import { RecordDialog } from './RecordDialog';
import { INBOX_TONES, useDecideEntry, useEntry, type EntryDecision, type InboxItem } from './integrations';

const FIELDS_REFUSED = 'validation.failed';
const WRITTEN = { overflowWrap: 'anywhere' } as const;

/** Why the entry failed. The server names each field with the codes that refused it, as in "lines[0].sku: not_supported". */
function EntryError({ item: { error, errorFields } }: { item: InboxItem }) {
  const { t } = useTranslation();
  const reasonOf = (code: string) => {
    const key = code.replaceAll('.', '_');
    return t(`fieldError.${isFieldError(key) ? key : 'invalid'}`);
  };
  const title = error === null ? t('integrations.inbox.unexpected')
    : error === FIELDS_REFUSED ? t('integrations.inbox.fields') : problemText(t, error);
  return (
    <VStack gap={1}>
      <Text>{title}</Text>
      {errorFields.map((line) => {
        const [field = '', codes = ''] = line.split(': ');
        return <Text key={line} style={WRITTEN}>{`${field}: ${codes.split(', ').map(reasonOf).join(' ')}`}</Text>;
      })}
    </VStack>
  );
}

/** One entry with its content. While it waits in the queue of errors, a person replays or dismisses it. */
export function EntryDialog({ id, onClose }: { id: string; onClose: () => void }) {
  const { t } = useTranslation();
  const dates = useDates();
  const { data, error } = useEntry(id);
  const send = useDecideEntry(id);
  const item = data?.item;
  const decide = useMutation({ mutationFn: ({ decision, version }: { decision: EntryDecision; version: number }) => send(decision, version) });
  const meaning = useRef<HTMLElement>(null);
  // A decision takes its own buttons away.
  useFocusAfter(item?.state === 'Failed', meaning);
  return (
    <RecordDialog title={t('integrations.inbox.entry')} subtitle={item?.key} error={error} isLoading={!data && !error} onClose={onClose}>
      {data && item && (
        <>
          <Text ref={meaning} tabIndex={-1}>{t(`integrations.inbox.means.${item.state}`)}</Text>
          <ProblemBanner error={decide.error} />
          {decide.data && (decide.data.state === 'Failed'
            ? <Banner role="status" status="warning" container="card" title={t('integrations.inbox.stillFailed')} />
            : <Done text={t('integrations.inbox.changed')} />)}
          {item.state === 'Failed' && (
            <HStack gap={2} wrap="wrap">
              <Button
                label={t('integrations.inbox.replay')}
                isLoading={decide.isPending && decide.variables.decision === 'replay'}
                isDisabled={decide.isPending && decide.variables.decision !== 'replay'}
                onClick={() => decide.mutate({ decision: 'replay', version: item.version })}
              />
              <ConfirmButton
                label={t('integrations.inbox.dismiss')}
                question={t('integrations.inbox.dismissQuestion')}
                subject={`${item.id} ${String(item.version)}`}
                // The dialog names the refusal itself: this button goes away when somebody else was faster.
                onConfirm={() => new Promise((resolve) => {
                  decide.mutate({ decision: 'dismiss', version: item.version }, { onSettled: resolve });
                })}
              />
            </HStack>
          )}
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('locations.state')}>
              <Badge variant={INBOX_TONES[item.state]} label={t(`integrations.inboxStates.${item.state}`)} />
            </MetadataListItem>
            {item.state === 'Failed' && <MetadataListItem label={t('integrations.inbox.error')}><EntryError item={item} /></MetadataListItem>}
            <MetadataListItem label={t('integrations.compare.record')}>
              {t('integrations.inbox.versionOf', { kind: t(`integrations.kinds.${item.kind}`), version: item.externalVersion })}
            </MetadataListItem>
            <MetadataListItem label={t('integrations.system')}>{item.sourceSystem}</MetadataListItem>
            <MetadataListItem label={t('members.site')}>{item.facilityName}</MetadataListItem>
            <MetadataListItem label={t('integrations.inbox.received')}>{dates.dateTime(item.receivedAt)}</MetadataListItem>
            {item.appliedAt && <MetadataListItem label={t('integrations.inbox.applied')}>{dates.dateTime(item.appliedAt)}</MetadataListItem>}
            <MetadataListItem label={t('integrations.attempts')}>{String(item.attempts)}</MetadataListItem>
            {item.purchaseOrderId && (
              <MetadataListItem label={t('integrations.inbox.order')}>
                <Link href={orderAddress(item.purchaseOrderId)}>{t('integrations.inbox.openOrder')}</Link>
              </MetadataListItem>
            )}
          </MetadataList>
          <OutsideText title={t('integrations.content')} content={data.content} />
        </>
      )}
    </RecordDialog>
  );
}
