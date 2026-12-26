import { useVersion } from '../requestCatalog/catalog';
import { askableFields } from './routing';
import type { RoutingNames } from './useRoutingNames';

/** The questions of the newest version of a service that a rule can ask for. Null without a service or a published form. */
export function useServiceForm(names: RoutingNames, serviceId: string | null) {
  const number = names.services?.find(({ id }) => id === serviceId)?.publishedNumber ?? null;
  const { data, error } = useVersion(serviceId ?? '', number ?? 0, serviceId !== null && number !== null);
  return { fields: data ? askableFields(data.definition) : null, error };
}
