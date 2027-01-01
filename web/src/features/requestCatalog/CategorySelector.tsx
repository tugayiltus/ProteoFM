import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { placeName } from '../assets/assets';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { inTreeOrder } from './tree';

interface Props {
  label: string;
  placeholder: string;
  value: string | null;
  onChange: (id: string) => void;
  /** Categories that cannot be chosen here. */
  without?: ReadonlySet<string>;
  isRequired?: boolean;
  status?: { type: 'error'; message: string } | undefined;
}

/** Chooses a category in use. The names above it tell apart those with the same name. Leaving it empty gives an empty text. */
export function CategorySelector({ label, placeholder, value, onChange, without, isRequired = false, status }: Props) {
  const { t } = useTranslation();
  const { data, error } = useAllRequestCategories();
  const offered = inTreeOrder(data ?? []).filter(({ category }) => (category.isActive || category.id === value) && !without?.has(category.id));
  return (
    <VStack gap={2}>
      <ProblemBanner error={error} />
      <Selector
        label={label}
        placeholder={placeholder}
        value={value || null}
        options={offered.map(({ category, path }) => ({
          value: category.id,
          label: category.isActive ? placeName([...path, category.name]) : `${placeName([...path, category.name])} (${t('departments.inactive')})`,
        }))}
        onChange={(id) => onChange(id ?? '')}
        hasClear
        hasSearch
        isRequired={isRequired}
        {...(status && { status })}
      />
    </VStack>
  );
}
