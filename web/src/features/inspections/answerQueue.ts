import { ApiError } from '../../api/client';
import { isPassing } from '../../api/queries';
import type { Answer } from '../procedures/answers';
import { textOf } from '../procedures/differences';
import type { InspectionDetails } from './inspections';

/** An answer that the server has not confirmed. */
export interface Draft {
  answer: Answer | null;
  /** The number of the saved answer that the person saw when they began this one. */
  version: number;
  /** What was sent before without a clear end. When the server has one of these, it is no answer of somebody else. */
  unconfirmed: (Answer | null)[];
  state: 'waiting' | 'saving' | 'failed' | 'conflict';
  error: unknown;
}

export type Drafts = Readonly<Record<string, Draft>>;
/** What a tab keeps of a draft for the case that the session ends. */
export type KeptDrafts = Record<string, Pick<Draft, 'answer' | 'version' | 'unconfirmed'>>;

interface Server {
  save: (fieldId: string, version: number, answer: Answer | null) => Promise<InspectionDetails>;
  read: () => Promise<InspectionDetails>;
}

/** A person who types is not interrupted by a request for each letter. */
export const TYPING_PAUSE_MS = 600;
const CONFLICT = 'version.conflict';
const HIDDEN = 'inspection.hidden_field';
/** Refusals that say that the page is behind the server. */
const OUTDATED = [CONFLICT, HIDDEN, 'inspection.wrong_status', 'auth.forbidden'];

const isSame = (one: Answer | null, other: Answer | null) => textOf(one) === textOf(other);
const codeOf = (error: unknown) => (error instanceof ApiError ? error.code : null);
const savedIn = ({ answers }: InspectionDetails, fieldId: string) => answers.find((one) => one.fieldId === fieldId);

/**
 * Saves answers, one at a time for each question. An answer leaves the queue only when the server has it,
 * when the person gives it up, or when its question no longer applies.
 */
export class AnswerQueue {
  private drafts: Drafts = {};
  private readonly timers = new Map<string, ReturnType<typeof setTimeout>>();
  private readonly listeners = new Set<() => void>();

  constructor(private readonly server: Server) {}

  readonly subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  readonly read = () => this.drafts;

  /** Takes up what the tab kept and sends it. Answers that were given since then stay. */
  restore(kept: KeptDrafts) {
    for (const [fieldId, draft] of Object.entries(kept)) {
      if (!this.drafts[fieldId]) {
        this.put(fieldId, { ...draft, state: 'waiting', error: null });
        void this.send(fieldId);
      }
    }
  }

  /** Takes a new answer. `version` is the number of the saved one, 0 when there is none. */
  change(fieldId: string, answer: Answer | null, version: number, pause = 0) {
    const draft = this.drafts[fieldId];
    if (answer === null && (draft?.version ?? version) === 0 && (draft?.unconfirmed ?? []).length === 0) {
      // Nothing was ever sent, so there is nothing to take back.
      this.drop(fieldId);
      return;
    }

    const base = draft ?? { version, unconfirmed: [] };
    // The question about the answer of somebody else waits for its decision. The own answer can change until then.
    const state = draft?.state === 'conflict' || draft?.state === 'saving' ? draft.state : 'waiting';
    this.put(fieldId, { version: base.version, unconfirmed: base.unconfirmed, answer, state, error: state === 'conflict' ? draft?.error : null });
    if (state === 'waiting') {
      this.stopTimer(fieldId);
      this.timers.set(fieldId, setTimeout(() => void this.send(fieldId), pause));
    }
  }

  /** Tries again to save one answer. */
  retry(fieldId: string) {
    const draft = this.drafts[fieldId];
    if (draft?.state === 'failed' || draft?.state === 'waiting') {
      void this.send(fieldId);
    }
  }

  /** Tries again what a lost connection or a troubled server has stopped. */
  retryAll() {
    for (const [fieldId, { state, error }] of Object.entries(this.drafts)) {
      if (state === 'failed' && isPassing(error)) {
        void this.send(fieldId);
      }
    }
  }

  /** Puts the own answer in the place of the one that somebody else has saved, which the person has seen. */
  keepMine(fieldId: string, version: number) {
    const draft = this.drafts[fieldId];
    if (draft?.state === 'conflict') {
      this.put(fieldId, { ...draft, version, unconfirmed: [], state: 'waiting', error: null });
      void this.send(fieldId);
    }
  }

  /** Gives the own answer up, so that the saved one counts. */
  drop(fieldId: string) {
    this.stopTimer(fieldId);
    if (!this.drafts[fieldId]) {
      return;
    }

    this.drafts = Object.fromEntries(Object.entries(this.drafts).filter(([id]) => id !== fieldId));
    this.tell();
  }

  /** Stops the timers. What waits stays with the tab. */
  close() {
    this.timers.forEach((timer) => { clearTimeout(timer); });
    this.timers.clear();
  }

  private async send(fieldId: string) {
    this.stopTimer(fieldId);
    const draft = this.drafts[fieldId];
    if (!draft || draft.state === 'saving') {
      return;
    }

    const { answer, version } = draft;
    this.put(fieldId, { ...draft, unconfirmed: [...draft.unconfirmed, answer], state: 'saving', error: null });
    try {
      this.settle(fieldId, answer, await this.server.save(fieldId, version, answer));
    } catch (error) {
      await this.explain(fieldId, error);
    }
  }

  /** The server has the answer that was sent. A newer one follows it. */
  private settle(fieldId: string, sent: Answer | null, details: InspectionDetails) {
    const draft = this.drafts[fieldId];
    if (!draft) {
      return;
    }

    if (isSame(draft.answer, sent)) {
      this.drop(fieldId);
      return;
    }

    this.put(fieldId, { ...draft, version: savedIn(details, fieldId)?.version ?? 0, unconfirmed: [], state: 'waiting', error: null });
    void this.send(fieldId);
  }

  private async explain(fieldId: string, error: unknown) {
    const code = codeOf(error);
    if (code === null || !OUTDATED.includes(code)) {
      this.fail(fieldId, error);
      return;
    }

    try {
      const details = await this.server.read();
      const draft = this.drafts[fieldId];
      const saved = savedIn(details, fieldId);
      if (!draft) {
        return;
      }

      if (code === HIDDEN && !details.fields.some((state) => state.fieldId === fieldId && state.isVisible)) {
        // Another answer has taken the question away, so there is nothing left to answer.
        this.drop(fieldId);
      } else if (code === CONFLICT && draft.unconfirmed.some((one) => isSame(one, saved?.answer ?? null))) {
        this.settle(fieldId, saved?.answer ?? null, details);
      } else if (code === CONFLICT) {
        this.put(fieldId, { ...draft, state: 'conflict', error });
      } else {
        this.fail(fieldId, error);
      }
    } catch (failure) {
      this.fail(fieldId, failure);
    }
  }

  private fail(fieldId: string, error: unknown) {
    const draft = this.drafts[fieldId];
    if (draft) {
      this.put(fieldId, { ...draft, state: 'failed', error });
    }
  }

  private put(fieldId: string, draft: Draft) {
    this.drafts = { ...this.drafts, [fieldId]: draft };
    this.tell();
  }

  private stopTimer(fieldId: string) {
    clearTimeout(this.timers.get(fieldId));
    this.timers.delete(fieldId);
  }

  private tell() {
    this.listeners.forEach((listener) => { listener(); });
  }
}
