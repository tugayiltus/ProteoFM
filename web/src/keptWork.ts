/** What a person has typed but not saved, by whom it is and what it belongs to. */
export interface WorkName { organizationId: string; personId: string; what: string }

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
    } catch (error) {
      // The storage is full or closed. The work stays in the editor, and older work must not come back in its place.
      window.sessionStorage.removeItem(keyOf(name));
      console.error('Unsaved work cannot be kept in this tab', error);
    }
  },
  forget: (name: WorkName) => { window.sessionStorage.removeItem(keyOf(name)); },
  forgetAll: () => {
    Object.keys(window.sessionStorage).filter((key) => key.startsWith(PREFIX)).forEach((key) => { window.sessionStorage.removeItem(key); });
  },
};
