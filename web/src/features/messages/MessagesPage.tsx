import { Button } from '@astryxdesign/core/Button';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ConnectionNotice } from './ConnectionNotice';
import { ConversationList } from './ConversationList';
import { NewConversationDialog } from './NewConversationDialog';

export default function MessagesPage() {
  const { t } = useTranslation();
  const [isStarting, setIsStarting] = useState(false);
  return (
    <Page title={t('messages.title')} actions={<Button label={t('messages.start')} variant="primary" onClick={() => setIsStarting(true)} />}>
      <ConnectionNotice />
      <ConversationList />
      {isStarting && <NewConversationDialog onClose={() => setIsStarting(false)} />}
    </Page>
  );
}
