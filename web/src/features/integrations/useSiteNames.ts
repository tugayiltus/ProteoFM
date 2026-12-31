import { useTranslation } from 'react-i18next';
import { sampleName } from '../../shell/samples';
import { useLocationTree } from '../locations/locations';

/** So many names fit into a cell of a list. */
const MOST_NAMES = 3;

/** The sites of a connection in words. A person who may not see the places reads how many there are. */
export function useSiteNames() {
  const { t } = useTranslation();
  const { data: locations } = useLocationTree();
  const names = new Map((locations ?? []).map((item) => [item.id, sampleName(t, item)]));
  return (ids: readonly string[], most = MOST_NAMES) => {
    const known = ids.flatMap((id) => names.get(id) ?? []).slice(0, most);
    const more = ids.length - known.length;
    if (known.length === 0) {
      return t('integrations.siteCount', { count: ids.length });
    }

    return more > 0 ? `${known.join(', ')} ${t('integrations.moreSites', { count: more })}` : known.join(', ');
  };
}
