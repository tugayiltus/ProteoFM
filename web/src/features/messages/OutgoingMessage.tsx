import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { MessageFrame, Small, Written } from './ThreadMessage';
import type { Outgoing } from './outgoing';

/** A message that the server has not confirmed yet. Sending it again is safe, because it keeps its key. */
export function OutgoingMessage({ message, onSendAgain, onChange, onRemove }: {
  message: Outgoing;
  onSendAgain: () => void;
  /** Takes the message back into the field, after the server has refused it. */
  onChange: () => void;
  onRemove: () => void;
}) {
  const { t } = useTranslation();
  const { error, text, people, files, work } = message;
  const isUnconfirmed = isPassing(error);
  return (
    <VStack gap={2}>
      <MessageFrame
        isOwn
        author={t('messages.you')}
        metadata={<Text type="supporting" color="secondary" role="status">{t(error ? 'messages.notSent' : 'messages.sending')}</Text>}
      >
        {text && <Written>{text}</Written>}
        {people.length > 0 && <Small>{t('messages.named', { names: people.map((person) => person.name).join(', ') })}</Small>}
        {files.map((file) => <Small key={file.id}>{file.name}</Small>)}
        {work && <Small>{work.label}</Small>}
      </MessageFrame>
      {error && (
        <>
          {isUnconfirmed ? <Banner role="alert" status="warning" container="card" title={t('messages.unconfirmed')} /> : <ProblemBanner error={error} />}
          <HStack gap={2} wrap="wrap" hAlign="end">
            <Button label={t('messages.sendAgain')} variant="primary" onClick={onSendAgain} />
            {!isUnconfirmed && <Button label={t('messages.change')} onClick={onChange} />}
            <ConfirmButton
              label={t('messages.throwAway')}
              question={t(isUnconfirmed ? 'messages.throwAwayUnconfirmed' : 'messages.throwAwayQuestion')}
              onConfirm={() => Promise.resolve(onRemove())}
            />
          </HStack>
        </>
      )}
    </VStack>
  );
}
