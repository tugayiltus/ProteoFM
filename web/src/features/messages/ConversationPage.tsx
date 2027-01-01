import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Switch } from '@astryxdesign/core/Switch';
import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { BesideConversations } from './BesideConversations';
import { ConnectionNotice } from './ConnectionNotice';
import { Presence } from './Presence';
import { ThreadView } from './ThreadView';
import { isClosed, MESSAGES_ADDRESS, useConversation, useMute } from './messages';
import { useThread } from './thread';
import { endConversations, useLive } from './usePresenceSync';

function OpenConversation({ id }: { id: string }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const orgId = useOrgId();
  const { data: conversation, error } = useConversation(id);
  const thread = useThread(id);
  const mute = useMute(id);
  const problem = error ?? thread.error;
  const hasEnded = isClosed(problem);
  useEffect(() => {
    if (hasEnded) {
      endConversations(client, orgId, [id]);
    }
  }, [hasEnded, client, orgId, id]);
  if (hasEnded) {
    return null;
  }

  return (
    <Page
      title={conversation?.name ?? t('messages.title')}
      actions={<Button label={t('messages.all')} variant="ghost" href={MESSAGES_ADDRESS} />}
    >
      <ConnectionNotice />
      <BesideConversations openId={id}>
        <ProblemBanner error={problem ?? mute.error} />
        {conversation && (
          <>
            <Presence conversation={conversation} />
            <Switch
              label={t('messages.mute')}
              description={t('messages.muteHelp')}
              value={conversation.isMuted}
              onChange={(isMuted) => mute.mutate(isMuted)}
              isDisabled={mute.isPending}
            />
          </>
        )}
        {(!conversation || !thread.data) && !problem && <Spinner label={t('common.loading')} />}
        {conversation && thread.data && <ThreadView conversation={conversation} thread={thread.data} />}
      </BesideConversations>
    </Page>
  );
}

/** One conversation. When the person stops taking part, nothing of it stays on the screen. */
function Conversation({ id }: { id: string }) {
  const { t } = useTranslation();
  const { closed, hasEnded } = useLive();
  const isOver = hasEnded || closed.includes(id);
  useFocusAfter(!isOver);
  return isOver ? (
    <Page title={t('messages.title')}>
      <EmptyState
        headingLevel={2}
        title={t('messages.closed')}
        description={t('messages.closedHelp')}
        actions={<Button label={t('messages.all')} href={MESSAGES_ADDRESS} />}
      />
    </Page>
  ) : <OpenConversation id={id} />;
}

export default function ConversationPage() {
  const { id = '' } = useParams();
  return <Conversation key={id} id={id} />;
}
