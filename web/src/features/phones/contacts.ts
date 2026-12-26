/** The Contact Picker API. The type definitions of TypeScript do not have it, because only some browsers do. */
interface ContactsManager {
  select(properties: ['tel'], options: { multiple: false }): Promise<{ tel?: string[] }[]>;
}

const managerOf = (browser: Navigator) => (browser as Navigator & { contacts?: ContactsManager }).contacts;

export const canPickContact = () => typeof managerOf(navigator)?.select === 'function';

/**
 * Lets the person choose one entry in the list of the browser. The app never sees the list, asks only for the numbers of
 * the chosen entry and sends nothing here. Undefined means that the person closed the list.
 */
export async function pickNumbers(): Promise<string[] | undefined> {
  const [entry] = await managerOf(navigator)?.select(['tel'], { multiple: false }) ?? [];
  return entry && [...new Set((entry.tel ?? []).map((number) => number.trim()).filter((number) => number !== ''))];
}
