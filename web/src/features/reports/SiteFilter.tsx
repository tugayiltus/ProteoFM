import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';
import { isAllowedIn, type Permission } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';

const NO_DEPENDENTS: readonly string[] = [];

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  /** One of these rights in a site is enough to choose it. */
  rights: readonly Permission[];
  /** What stands there without a choice. Without this it means every site. */
  placeholder?: string;
  /** The filters whose choices belong to one site. Another site empties them. */
  dependents?: readonly string[];
}

/** The sites in which the person has a right. The choice stands in the address. Whoever may not see the places has no choice here, and that is no failure. */
export function SiteFilter({ address, rights, placeholder, dependents = NO_DEPENDENTS }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: tree, error } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && rights.some((right) => isAllowedIn(account, right, id)));
  return (
    <VStack gap={2}>
      <ProblemBanner error={isPassing(error) ? error : null} />
      <Selector
        label={t('members.site')}
        value={address.id('site')}
        placeholder={placeholder ?? t('members.anySite')}
        options={sites.map((item) => namedOption(t, item))}
        onChange={(value) => (dependents.length === 0
          ? address.change('site', value)
          : address.changeAll({ ...Object.fromEntries(dependents.map((name) => [name, null])), site: value }))}
        hasClear
        hasSearch
      />
    </VStack>
  );
}
