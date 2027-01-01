import { useTranslation } from 'react-i18next';
import { assetEntry, useAsset, type Entry } from '../assets/assets';
import { useUnreadLabel } from '../insights/useUnreadLabel';

/** The asset behind an id in a filter. One that cannot be read stays a choice with a text, so that it can be taken away. */
export function useChosenAsset(id: string | null): Entry | null {
  const { t } = useTranslation();
  const unread = useUnreadLabel();
  const { data, error } = useAsset(id);
  if (id === null) {
    return null;
  }

  return data ? assetEntry(t, data) : { id, label: unread(error) };
}
