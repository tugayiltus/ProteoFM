import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { CandidatePicker } from './CandidatePicker';
import { useUnconfirmedComment } from './commentQueries';
import { isSettled, useSendWork } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

interface Props { workOrder: WorkOrderDetails; onSaved: () => void; onClose: () => void }

/**
 * Writes a comment and tells the people it is meant for. A comment cannot be changed or removed.
 * While the answer to one is missing, only this comment can be sent, as it was.
 */
export function CommentDialog({ workOrder: { id, title }, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const [sent, keepSent] = useUnconfirmedComment(id);
  const [people, setPeople] = useState(sent?.people ?? []);
  const form = useForm({
    initial: { text: sent?.text ?? '', mentions: '' },
    required: ['text'],
    submit: async ({ text }) => {
      // The comment counts as unconfirmed from the first moment, because the dialog can be closed before the answer.
      keepSent({ text, people });
      try {
        const body = { text: text.trim(), mentions: people.map((person) => person.id) };
        await send([orgId, id, 'comment', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/comments', { params: { path: { orgId, id } }, body, headers }))
        ));
      } catch (error) {
        // A refusal of the first try is an answer. Later only some refusals prove that the first try has not arrived.
        if (sent ? isSettled(error) : !isPassing(error)) {
          keepSent(null);
        }

        throw error;
      }

      keepSent(null);
      onSaved();
      onClose();
    },
  });
  const isGivenUp = useRef(false);
  useEffect(() => {
    // The button for another comment is gone with its message. The focus goes on to the text, which is free now.
    if (sent === null && isGivenUp.current) {
      isGivenUp.current = false;
      document.getElementById(formId)?.querySelector('textarea')?.focus();
    }
  }, [sent, formId]);
  const giveUp = () => {
    isGivenUp.current = true;
    keepSent(null);
  };
  const isUnconfirmed = sent !== null && !form.isPending;
  return (
    <EditDialog
      title={t('workPage.addComment')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved || isUnconfirmed || (people.length > 0 && !form.isPending)}
      isSaving={form.isPending}
      saveLabel={t(isUnconfirmed ? 'fieldWork.sendAgain' : 'workPage.sendComment')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      {isUnconfirmed && (
        <Banner
          status="warning"
          container="card"
          title={t('workPage.commentUnconfirmed')}
          description={t('workPage.commentUnconfirmedHelp')}
          endContent={<Button label={t('workPage.commentDiscard')} onClick={giveUp} />}
        />
      )}
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('text')} label={t('workPage.comment')} description={t('workPage.commentHelp')} isDisabled={sent !== null} />
      </form>
      {sent === null && (
        <CandidatePicker
          workOrderId={id}
          purpose="mention"
          label={t('workPage.mentions')}
          help={t('workPage.mentionsHelp')}
          chosen={people}
          onChange={(chosen) => {
            setPeople(chosen);
            // Clears the refusal of the choice before.
            form.set('mentions', '');
          }}
          status={form.field('mentions').status}
        />
      )}
      {sent !== null && people.length > 0 && <Text>{t('workPage.mentioned', { names: people.map((person) => person.name).join(', ') })}</Text>}
    </EditDialog>
  );
}
