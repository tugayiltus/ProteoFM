import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { CONNECTION_FILTER, useAllConnections } from './integrations';

/** Narrows a list to one connection. Closed ones are there as well, because what they sent stays. */
export function ConnectionFilter({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { data } = useAllConnections();
  const chosen = address.id(CONNECTION_FILTER);
  const options = data?.map(({ id, name, sourceSystem }) => ({ value: id, label: `${name} · ${sourceSystem}` })) ?? [];
  // A filter that is on has to be seen, also before the names are there and when the connection is not among them.
  const isMissing = chosen !== null && !options.some(({ value }) => value === chosen);
  return (
    <Selector
      label={t('integrations.connection')}
      placeholder={t('integrations.any')}
      options={isMissing ? [...options, { value: chosen, label: t('integrations.chosen') }] : options}
      value={chosen}
      onChange={(value) => address.change(CONNECTION_FILTER, value)}
      hasClear
      hasSearch
    />
  );
}
