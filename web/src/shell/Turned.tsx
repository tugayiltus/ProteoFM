import { useTranslation } from 'react-i18next';
import { Done } from './Done';

interface Change<T> { isSuccess: boolean; variables: T | undefined }

const storedName = ({ name }: { name: string | null }) => name ?? '';

/** Tells that a record of a list has been turned on or off. The row itself changes without a word. */
export function Turned<T extends { name: string | null; isActive: boolean }>({ by: { isSuccess, variables }, nameOf = storedName }: {
  by: Change<T>;
  /** For records whose name is not stored with them. */
  nameOf?: (record: T) => string;
}) {
  const { t } = useTranslation();
  // The record is the one that was sent, so it still has the state from before.
  return isSuccess && variables && <Done text={t(variables.isActive ? 'common.deactivated' : 'common.activated', { name: nameOf(variables) })} />;
}
