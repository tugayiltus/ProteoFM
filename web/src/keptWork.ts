/** What a person has typed but not saved, by whom it is and what it belongs to. */
export interface WorkName { organizationId: string; personId: string; what: string }

/** The names of the work that the storage did not take, for the pages that show it. */
let lost: ReadonlySet<string> = new Set();
const listeners = new Set<() => void>();

function mark(key: string, isLost: boolean) {
  if (lost.has(key) !== isLost) {
    lost = new Set(isLost ? [...lost, key] : [...lost].filter((one) => one !== key));
    listeners.forEach((listener) => { listener(); });
  }
}

const PREFIX = 'proteofm.work:';
const keyOf = ({ organizationId, personId, what }: WorkName) => `${PREFIX}${organizationId}:${personId}:${what}`;

/**
 * Keeps unsaved work in this tab, for the case that the session ends before it is saved.
 * It is found again only under its own person and organization, and a deliberate sign-out removes all of it.
 */
export const keptWork = {
  read: (name: WorkName): unknown => {
    const text = window.sessionStorage.getItem(keyOf(name));
    return text === null ? null : JSON.parse(text);
  },
  keep: (name: WorkName, work: object) => {
    try {
      window.sessionStorage.setItem(keyOf(name), JSON.stringify(work));
      mark(keyOf(name), false);
    } catch (error) {
      // The storage is full or closed. The work stays in the editor, and older work must not come back in its place.
      window.sessionStorage.removeItem(keyOf(name));
      mark(keyOf(name), true);
      console.error('Unsaved work cannot be kept in this tab', error);
    }
  },
  forget: (name: WorkName) => {
    window.sessionStorage.removeItem(keyOf(name));
    mark(keyOf(name), false);
  },
  /** Whether the storage did not take the last state of this work. */
  isLost: (name: WorkName) => lost.has(keyOf(name)),
  subscribe: (listener: () => void) => {
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  },
  forgetAll: () => {
    Object.keys(window.sessionStorage).filter((key) => key.startsWith(PREFIX)).forEach((key) => { window.sessionStorage.removeItem(key); });
    lost.forEach((key) => { mark(key, false); });
  },
};
