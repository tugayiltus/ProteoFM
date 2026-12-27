import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { namedOption } from '../../shell/samples';
import type { PlannedSite } from './workforce';

/** The site whose people the page shows. One is always chosen, because shifts and rights belong to a site. */
export function SitePicker({ sites, value, onChange }: { sites: readonly PlannedSite[]; value: string; onChange: (site: string) => void }) {
  const { t } = useTranslation();
  return (
    <Selector label={t('members.site')} value={value} options={sites.map((item) => namedOption(t, item))} onChange={onChange} hasSearch />
  );
}
