import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { PHOTO } from './files';
import { NORTH } from './people';
import { PUMP_CHECK } from './workOrders';

type ConversationItem = components['schemas']['ConversationItem'];
type ConversationPerson = components['schemas']['ConversationPerson'];
type MessageItem = components['schemas']['MessageItem'];

const id = (end: string) => `0199b3a0-0000-7000-8000-0000000e${end}`;

export const BORA: ConversationPerson = { id: id('0101'), name: 'Bora Kaya', isOnline: true, lastSeenAt: '2026-12-26T09:00:00Z', duty: 'OffDuty' };
export const CEM: ConversationPerson = { id: id('0102'), name: 'Cem Demir', isOnline: false, lastSeenAt: '2026-12-25T15:00:00Z', duty: 'OnDuty' };
export const SELF: ConversationPerson = { id: id('0103'), name: 'Ada Yılmaz', isOnline: true, lastSeenAt: '2026-12-26T09:00:00Z', duty: 'Unknown' };

export const DIRECT: ConversationItem = {
  id: id('0201'), kind: 'Direct', name: BORA.name, personId: BORA.id, departmentId: null, canWrite: true,
  lastSequence: 3, lastMessageAt: '2026-12-26T09:00:00Z', readSequence: 1, unreadCount: 1, isMuted: false,
};
export const WORKSHOP: ConversationItem = {
  id: id('0202'), kind: 'Department', name: 'Workshop', personId: null, departmentId: id('0301'), canWrite: true,
  lastSequence: 0, lastMessageAt: null, readSequence: 0, unreadCount: 0, isMuted: true,
};

export const message = (sequence: number, more: Partial<MessageItem> = {}): MessageItem => ({
  id: id(`1${String(sequence).padStart(3, '0')}`), sequence, authorName: BORA.name, isOwn: false, text: `Text ${sequence}`, mentions: [], mentionsReader: false,
  files: [], work: null, createdAt: '2026-12-26T09:00:00Z', ...more,
});

/** One old message, an own one, and one that the person has not read. It has everything that a message can carry. */
export const THREAD = [
  message(1, { text: 'The pump is loud.' }),
  message(2, { text: 'I will look at it.', isOwn: true, authorName: 'Ada Yılmaz' }),
  message(3, {
    text: 'Here is a picture.', mentions: ['Ada Yılmaz'], mentionsReader: true, files: [PHOTO],
    work: { id: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title },
  }),
];

export const CONVERSATIONS = `/orgs/${NORTH.id}/conversations`;
export const ONE = `${CONVERSATIONS}/${DIRECT.id}`;

/** Answers for the messages, with a direct conversation that can be opened. */
export function onMessages(server: FakeApi, thread: MessageItem[] = THREAD) {
  const all = [...thread];
  return server.on({
    [`GET ${CONVERSATIONS}`]: () => ({ items: [DIRECT, WORKSHOP], total: 2 }),
    [`GET ${CONVERSATIONS}/people`]: { items: [{ id: BORA.id, name: BORA.name }, { id: CEM.id, name: CEM.name }], total: 2 },
    [`GET ${CONVERSATIONS}/departments`]: [{ id: WORKSHOP.departmentId, name: WORKSHOP.name }],
    [`GET ${ONE}`]: () => ({ ...DIRECT, lastSequence: all.length }),
    [`GET ${ONE}/people`]: { items: [SELF, BORA], total: 2 },
    [`GET ${ONE}/messages`]: (_body, _path, query) => {
      const after = Number(query?.get('after') ?? 0);
      return { items: all.filter((item) => item.sequence > after), lastSequence: all.at(-1)?.sequence ?? 0, hasMore: false };
    },
    [`POST ${ONE}/messages`]: (body) => {
      const { text } = body as { text: string };
      const sent = message((all.at(-1)?.sequence ?? 0) + 1, { text, isOwn: true, authorName: 'Ada Yılmaz' });
      all.push(sent);
      return sent;
    },
    [`PUT ${ONE}/read`]: undefined,
    [`PUT ${ONE}/mute`]: undefined,
    [`GET /orgs/${NORTH.id}/messages/preference`]: { messages: 'Direct' },
    [`GET /orgs/${NORTH.id}/notification-preferences/mail`]: { comments: true, mentions: true, overdue: true, status: true, messages: true },
  });
}
