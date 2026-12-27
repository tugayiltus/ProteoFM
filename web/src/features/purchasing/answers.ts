import type { AnswerKind, Order } from './purchasing';

/** The answers that fit the state of an order. */
export const answersFor = (state: Order['state']): AnswerKind[] => {
  switch (state) {
    case 'Sent': return ['Accepted', 'Declined'];
    case 'Accepted': return ['Shipped', 'Declined'];
    case 'PartlyReceived': return ['Shipped'];
    default: return [];
  }
};
