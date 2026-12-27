import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { AnswerDialog } from './AnswerDialog';
import { ReceiveDialog } from './ReceiveDialog';
import { ReasonDialog } from './ReasonDialog';
import { answersFor } from './answers';
import { editOrderAddress, usePurchaseChanges, useRefreshPurchases, type OrderDetails } from './purchasing';

/** The steps that go with one press. Sending and revising ask first, because the vendor sees what comes of them. */
type Step = 'Submit' | 'Approve' | 'Send' | 'Revise';
type Asked = 'Send' | 'Revise' | 'Reject' | 'Cancel' | 'RecordAnswer' | 'Receive';

/** What the person can do with the order now. The server decides which steps there are. */
export function OrderSteps({ details }: { details: OrderDetails }) {
  const { t } = useTranslation();
  const { order, actions } = details;
  const changes = usePurchaseChanges();
  const refresh = useRefreshPurchases();
  const [asked, setAsked] = useState<Asked | null>(null);
  // Every step gives the order a new version, and only then its button is gone.
  const [left, setLeft] = useState<number | null>(null);
  useFocusAfter(asked !== null || left === order.version);
  const { id, version, number, state } = order;
  const close = () => setAsked(null);
  const step = useMutation({
    mutationFn: (name: Step) => {
      switch (name) {
        case 'Submit': return changes.submitOrder(id, version);
        case 'Approve': return changes.approveOrder(id, version);
        case 'Send': return changes.sendOrder(id, version);
        case 'Revise': return changes.reviseOrder(id, version);
      }
    },
    onSettled: close,
  });
  const go = (name: Step) => {
    setLeft(version);
    step.mutate(name);
  };
  const can = (action: typeof actions[number]) => actions.includes(action);
  const direct = (name: 'Submit' | 'Approve') => (
    <Button label={t(`purchases.do.${name}`)} variant="primary" isLoading={step.isPending && step.variables === name} onClick={() => go(name)} />
  );
  const ask = (name: Asked, isMain = false) => (
    <Button label={t(`purchases.do.${name}`)} {...(isMain && { variant: 'primary' })} onClick={() => setAsked(name)} />
  );
  const cancelLabel = t(state === 'PartlyReceived' ? 'purchases.do.CancelRest' : 'purchases.do.Cancel');
  const question = asked === 'Send' || asked === 'Revise' ? asked : null;
  return (
    <VStack gap={4}>
      <ProblemBanner error={step.error} />
      <Unconfirmed error={step.error} />
      {state === 'Submitted' && !can('Decide') && <Text>{t('purchases.waitsForDecision')}</Text>}
      {state === 'Rejected' && can('Revise') && <Text>{t('purchases.correctIt')}</Text>}
      {actions.length > 0 && (
        <HStack gap={2} vAlign="center" wrap="wrap">
          {can('Submit') && direct('Submit')}
          {can('Decide') && direct('Approve')}
          {can('Decide') && ask('Reject')}
          {can('Send') && ask('Send', true)}
          {can('Receive') && ask('Receive', true)}
          {can('Change') && <Link href={editOrderAddress(id)}>{t('purchases.do.Change')}</Link>}
          {can('Revise') && ask('Revise')}
          {can('RecordAnswer') && answersFor(state).length > 0 && ask('RecordAnswer')}
          {can('Cancel') && <Button label={cancelLabel} onClick={() => setAsked('Cancel')} />}
        </HStack>
      )}
      <AlertDialog
        isOpen={question !== null}
        onOpenChange={(isOpen) => !isOpen && close()}
        title={question ? t(`purchases.do.${question}`) : ''}
        description={question ? t(`purchases.questions.${question}`, { vendor: order.vendor.name }) : ''}
        actionLabel={question ? t(`purchases.do.${question}`) : ''}
        actionVariant="primary"
        cancelLabel={t('common.cancel')}
        isActionLoading={step.isPending}
        onAction={() => question && go(question)}
      />
      {asked === 'Receive' && <ReceiveDialog details={details} onClose={close} />}
      {asked === 'Reject' && (
        <ReasonDialog
          title={t('purchases.do.Reject')}
          subtitle={number}
          help={t('purchases.rejectHelp')}
          send={(reason) => changes.rejectOrder(id, { version, reason })}
          onClose={close}
        />
      )}
      {asked === 'Cancel' && (
        <ReasonDialog
          title={cancelLabel}
          subtitle={number}
          help={t(state === 'PartlyReceived' ? 'purchases.cancelRestHelp' : 'purchases.cancelOrderHelp')}
          send={(reason) => changes.cancelOrder(id, { version, reason })}
          onClose={close}
        />
      )}
      {asked === 'RecordAnswer' && (
        <AnswerDialog
          order={order}
          subtitle={t('purchases.recordAnswerHelp')}
          send={(answer) => changes.answerOrder(id, answer)}
          refresh={refresh}
          onClose={close}
        />
      )}
    </VStack>
  );
}
