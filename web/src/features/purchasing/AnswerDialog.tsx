import { Selector } from '@astryxdesign/core/Selector';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { useNumbers } from '../parts/useNumbers';
import { VendorDialog } from '../vendors/VendorDialog';
import type { AnswerKind, Order, VendorAnswer } from './purchasing';

/** The answers that fit the state of an order. */
export const answersFor = (state: Order['state']): AnswerKind[] => {
  switch (state) {
    case 'Sent': return ['Accepted', 'Declined'];
    case 'Accepted': return ['Shipped', 'Declined'];
    case 'PartlyReceived': return ['Shipped'];
    default: return [];
  }
};

/** What the vendor says about an order. The vendor writes it in the portal, or a purchaser after a call. */
export function AnswerDialog({ order, subtitle, send, refresh, onClose }: {
  order: Pick<Order, 'number' | 'state' | 'version'>; subtitle: string; send: (answer: VendorAnswer) => Promise<void>;
  refresh: () => Promise<void>; onClose: () => void;
}) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  // A repeated try sends the same version, so that it counts once.
  const [{ version, answers }] = useState({ version: order.version, answers: answersFor(order.state) });
  const form = useForm<string>({
    initial: { kind: answers[0] ?? '', text: '', expectedOn: '' },
    required: ({ kind }) => ['kind', ...(kind === 'Declined' ? ['text'] : [])],
    submit: async ({ kind = '', text = '', expectedOn = '' }) => {
      const answer = oneOf(answers, kind);
      if (!answer) {
        return;
      }

      const isDeclined = answer === 'Declined';
      if (!isDeclined) {
        numbers.check(['expectedOn'], 'invalid');
      }

      await send({ version, kind: answer, text: text.trim() || null, expectedOn: isDeclined ? null : expectedOn || null });
      onClose();
    },
  });
  return (
    <VendorDialog title={t('purchases.answerTitle', { number: order.number })} subtitle={subtitle} form={form} refresh={refresh} onClose={onClose}>
      <Selector
        {...form.field('kind')}
        label={t('purchases.answer')}
        options={answers.map((value) => ({ value, label: t(`purchases.answers.${value}`) }))}
      />
      {form.values.kind !== 'Declined' && (
        <DayInput label={t('purchases.expectedOn')} input={form.field('expectedOn')} onEntryErrorChange={numbers.watch('expectedOn')} />
      )}
      <TextArea {...form.field('text')} label={t('purchases.answerText')} description={t('purchases.answerTextHelp')} />
    </VendorDialog>
  );
}
