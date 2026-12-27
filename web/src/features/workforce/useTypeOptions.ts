import { useTranslation } from 'react-i18next';
import { typeName, useAllWorkTypes } from '../workCatalog/workCatalog';

/** The names of all work types, and a choice of those in use. A chosen type that is out of use stays in the choice. */
export function useTypeOptions(chosen: readonly string[] = []) {
  const { t } = useTranslation();
  const { data, error } = useAllWorkTypes(true);
  const types = data ?? [];
  return {
    error,
    options: types.filter(({ id, isActive }) => isActive || chosen.includes(id)).map((type) => ({ value: type.id, label: typeName(t, type) })),
    nameOf: (id: string) => types.filter((type) => type.id === id).map((type) => typeName(t, type)).join(''),
  };
}
